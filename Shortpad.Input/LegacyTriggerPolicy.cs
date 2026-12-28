namespace Shortpad.Input
{
    internal enum TriggerMouseButton { Other, Right, Middle, X1, X2 }
    internal enum MouseDownDecision { None, Prepare, PrepareWithTimer, PrepareWithMoveTimer }

    internal readonly record struct LegacyTriggerOptions(
        bool Middle, bool MiddleLong, bool RightLong, bool RightMove, bool X1, bool X2,
        bool Ctrl, bool CtrlRight, bool CtrlMiddle);

    // Pure decisions shared with the existing hook handlers. Timing and window effects stay in the adapter.
    internal static class LegacyTriggerPolicy
    {
        internal static bool IsOutsideTrigger(TriggerMouseButton button, LegacyTriggerOptions o) =>
            button == TriggerMouseButton.Middle && o.Middle ||
            button == TriggerMouseButton.X1 && o.X1 || button == TriggerMouseButton.X2 && o.X2;

        internal static bool CtrlMouseToggle(TriggerMouseButton button, bool ctrl, LegacyTriggerOptions o) =>
            ctrl && (button == TriggerMouseButton.Right && o.CtrlRight ||
                     button == TriggerMouseButton.Middle && o.CtrlMiddle);

        internal static MouseDownDecision MouseDown(TriggerMouseButton button, LegacyTriggerOptions o) => button switch
        {
            TriggerMouseButton.Right when o.RightMove => MouseDownDecision.PrepareWithMoveTimer,
            TriggerMouseButton.Right when o.RightLong => MouseDownDecision.PrepareWithTimer,
            TriggerMouseButton.Middle when o.Middle => MouseDownDecision.Prepare,
            TriggerMouseButton.Middle when o.MiddleLong => MouseDownDecision.PrepareWithTimer,
            TriggerMouseButton.X1 when o.X1 => MouseDownDecision.Prepare,
            TriggerMouseButton.X2 when o.X2 => MouseDownDecision.Prepare,
            _ => MouseDownDecision.None
        };

        internal static bool MouseRelease(TriggerMouseButton button, LegacyTriggerOptions o, double elapsedMs, double thresholdMs) =>
            elapsedMs <= thresholdMs && IsOutsideTrigger(button, o);

        internal static bool MouseLongPressEnabled(TriggerMouseButton button, LegacyTriggerOptions o) =>
            button == TriggerMouseButton.Right && o.RightLong || button == TriggerMouseButton.Middle && o.MiddleLong;

        internal static bool PrepareOnCtrl(bool isCtrl, bool windowHidden, LegacyTriggerOptions o) =>
            isCtrl && windowHidden && (o.CtrlMiddle || o.CtrlRight || o.Ctrl);

        internal static bool CtrlRelease(bool isCtrl, bool otherNonCtrlDown, LegacyTriggerOptions o, double elapsedMs, double thresholdMs) =>
            isCtrl && !otherNonCtrlDown && o.Ctrl && elapsedMs <= thresholdMs;

        internal static bool LongPress(double elapsedMs, double thresholdMs) => elapsedMs >= thresholdMs;
        internal static bool MouseMoved(double distance, double threshold) => distance > threshold;
    }
}
