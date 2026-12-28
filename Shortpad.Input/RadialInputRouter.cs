namespace Shortpad.Input
{
    internal enum InputEdge { Down, Up, Move, Cancel, Tick }
    internal readonly record struct RoutedInput(InputEdge Edge, int PhysicalKey, RadialPoint Point,
        long Time, bool Injected = false);
    internal readonly record struct RadialRouteContext(bool Enabled, bool Allowed, bool ConflictsWithLegacy,
        int TriggerKey, long Revision, uint EnabledMask, bool AllowEmpty = false);
    internal readonly record struct InputRouteResult(bool ForwardToLegacy, bool SuppressPhysical,
        RadialUpdate Update = default);

    internal interface IInputRouter
    {
        InputRouteResult Route(RoutedInput input, RadialRouteContext context);
    }

    // 由未来的输入适配器同步调用；不进行 I/O、不安装钩子、不访问 UI。
    internal sealed class RadialInputRouter(RadialOptions options, double diameter = 0) : IInputRouter
    {
        private readonly RadialMenuInputStateMachine machine = new(options, diameter);
        private int? ownedKey;
        private long token;

        public InputRouteResult Route(RoutedInput input, RadialRouteContext context)
        {
            // 注入的输入永远不会占有或释放物理手势。
            if (input.Injected) return new(true, false);
            if (ownedKey is not { } key)
            {
                if (input.Edge != InputEdge.Down || !context.Enabled || !context.Allowed ||
                    context.ConflictsWithLegacy || context.TriggerKey == 0 || input.PhysicalKey != context.TriggerKey)
                    return new(true, false);
                var begin = machine.Begin(input.Point, input.Time, context.Revision, context.EnabledMask, context.AllowEmpty);
                if (begin.Status != RadialStatus.Tracking) return new(true, false);
                ownedKey = input.PhysicalKey;
                token = begin.Token;
                return new(false, true, begin);
            }

            bool sameKey = input.PhysicalKey == key;
            if (input.Edge == InputEdge.Up && sameKey)
            {
                if (!context.Enabled || !context.Allowed || context.ConflictsWithLegacy || context.TriggerKey != key)
                    machine.Cancel(token);
                var release = machine.Release(token, input.Point, input.Time, context.Revision);
                ownedKey = null;
                token = 0;
                return new(false, true, release);
            }

            if (!context.Enabled || !context.Allowed || context.ConflictsWithLegacy || context.TriggerKey != key ||
                input.Edge == InputEdge.Cancel)
                return new(!(sameKey && input.Edge == InputEdge.Down), sameKey && input.Edge == InputEdge.Down, machine.Cancel(token));

            if (input.Edge == InputEdge.Down && sameKey) return new(false, true);
            if (input.Edge == InputEdge.Move) return new(true, false, machine.Move(token, input.Point, input.Time, context.Revision));
            if (input.Edge == InputEdge.Tick) return new(true, false, machine.TryExpire(token, input.Time, context.Revision));
            return new(true, false);
        }

        // 只有在适配器确认物理触发键已松开后，才可调用此方法。
        internal void ResetAfterVerifiedTriggerUp()
        {
            if (ownedKey == null) return;
            machine.Cancel(token);
            machine.ResetAfterVerifiedTriggerUp();
            ownedKey = null;
            token = 0;
        }
    }
}
