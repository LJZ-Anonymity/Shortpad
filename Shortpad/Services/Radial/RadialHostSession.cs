using Shortpad.Input;

namespace Shortpad.Services.Radial;

// Opt-in session used by the input host. It does not install hooks or access the UI.
// Route calls must be serialized by the caller; the commit gate independently guards async lookup.
internal sealed class RadialHostSession(Func<RadialActionRef, bool> valid,
    Func<RadialLayout, RadialCommitGate> createGate)
{
    private RadialConfiguration? configuration;
    private RadialInputRouter? router;
    private RadialCoordinateFrame frame;
    private WindowContextSnapshot? context;
    private RadialCommitGate? commitGate;
    private bool tracking;
    private int ownedKey;

    internal bool Arm(RadialConfiguration config, bool conflictsWithLegacy)
    {
        if (tracking) return false;
        config = RadialConfigurationStore.Upgrade(config);
        Disarm();
        if (!config.Enabled || config.TriggerKey == 0 || conflictsWithLegacy) return false;
        // Copy mutable arrays so editing a settings draft cannot change a live gesture.
        configuration = config with
        {
            Global = config.Global.ToArray(),
            Scenes = config.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
        };
        router = new(config.Options, config.Diameter);
        return true;
    }

    internal void Disarm()
    {
        commitGate?.Cancel();
        configuration = null;
        // Keep the router while a physical key is held so its release remains paired.
        if (!tracking) router = null;
        context = null;
    }

    internal InputRouteResult Begin(RoutedInput down, RadialCoordinateFrame coordinates,
        WindowContextSnapshot window, bool conflictsWithLegacy)
    {
        if (tracking || configuration is not { } config || router == null || down.Injected ||
            down.Edge != InputEdge.Down || down.PhysicalKey != config.TriggerKey || !window.Allowed ||
            window.WindowIdentity == 0 || conflictsWithLegacy || !coordinates.IsValid ||
            !coordinates.TryRelativeDip(down.Point, out var origin) || origin != default)
            return new(true, false);

        config.Scenes.TryGetValue(window.Scene ?? "", out var scene);
        var layout = RadialLayoutResolver.Resolve(config.Revision, window.WindowIdentity, config.Global, scene, valid,
            config.Scenes.GetValueOrDefault("common"));
        var result = router.Route(down with { Point = origin },
            new(true, true, false, config.TriggerKey, config.Revision, layout.EnabledMask, AllowEmpty: true));
        if (result.Update.Status != RadialStatus.Tracking) return result;
        frame = coordinates;
        context = window;
        ownedKey = down.PhysicalKey;
        tracking = true;
        commitGate?.Cancel();
        commitGate = createGate(layout);
        commitGate.Begin(result.Update.Token, layout);
        return result;
    }

    internal InputRouteResult Route(RoutedInput input, WindowContextSnapshot current, long configRevision,
        long topologyRevision, bool conflictsWithLegacy)
    {
        if (!tracking || router == null) return new(true, false);
        bool allowed = configuration != null && context != null && current.Allowed &&
            current.WindowIdentity == context.WindowIdentity && current.Revision == context.Revision &&
            string.Equals(current.Scene, context.Scene, StringComparison.OrdinalIgnoreCase) &&
            configRevision == configuration.Revision && topologyRevision == frame.TopologyRevision &&
            !conflictsWithLegacy && frame.TryRelativeDip(input.Point, out _);
        if (!allowed && !input.Injected) commitGate?.Cancel();
        frame.TryRelativeDip(input.Point, out var point);
        var result = router.Route(input with { Point = point }, new(allowed, allowed, conflictsWithLegacy,
            ownedKey, allowed ? configRevision : long.MinValue, 0));
        if (result.Update.Status == RadialStatus.Cancelled) commitGate?.Cancel();
        if (!input.Injected && input.Edge == InputEdge.Up && input.PhysicalKey == ownedKey)
        {
            tracking = false;
            if (configuration == null) router = null;
        }
        return result;
    }

    internal Task<bool> CommitAsync(RadialUpdate update) =>
        commitGate?.CommitAsync(update) ?? Task.FromResult(false);

    // Call only after the adapter has verified the physical trigger is up.
    internal void ResetAfterVerifiedTriggerUp()
    {
        commitGate?.Cancel();
        router?.ResetAfterVerifiedTriggerUp();
        tracking = false;
        context = null;
        if (configuration == null) router = null;
    }
}
