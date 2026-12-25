using System;
using System.Runtime.CompilerServices;

namespace Shortpad.Helpers.Common;

internal readonly record struct RadialOptions(double DeadZone, double MoveThreshold, long MaxAgeMs)
{
    internal bool IsValid => double.IsFinite(DeadZone) && double.IsFinite(MoveThreshold)
        && DeadZone >= 0 && MoveThreshold >= DeadZone && MaxAgeMs > 0;
}

internal enum RadialStatus { Ignored, Tracking, Cancelled, Committed }
internal readonly record struct RadialUpdate(RadialStatus Status, long Token, RadialDirection? Direction = null);

// Tokens identify physical gesture generations.
internal sealed class RadialMenuInputStateMachine
{
    private enum Phase { Idle, Tracking, WaitingForRelease }
    private readonly RadialOptions options;
    private Phase phase;
    private long sequence, token, revision, start, last;
    private byte mask;
    private RadialPoint anchor;
    private bool activated;

    internal RadialMenuInputStateMachine(RadialOptions options)
    {
        if (!options.IsValid) throw new ArgumentOutOfRangeException(nameof(options));
        this.options = options;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Begin(RadialPoint point, long timestampMs, long layoutRevision, byte enabledMask)
    {
        if (phase != Phase.Idle || timestampMs < 0 || enabledMask == 0 ||
            !double.IsFinite(point.X) || !double.IsFinite(point.Y) || sequence == long.MaxValue)
            return Ignore(0);
        token = ++sequence;
        anchor = point;
        start = last = timestampMs;
        revision = layoutRevision;
        mask = enabledMask;
        activated = false;
        phase = Phase.Tracking;
        return new(RadialStatus.Tracking, token);
    }

    private static RadialUpdate Ignore(long id) => new(RadialStatus.Ignored, id);
    private bool Valid(long time, long rev) => time >= last && time - start < options.MaxAgeMs && rev == revision;
    private RadialDirection? Candidate(RadialPoint point)
    {
        var direction = RadialMenuHitTest.Hit(anchor, point, options.DeadZone);
        return direction is { } d && (mask & (1 << (int)d)) != 0 ? d : null;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Move(long id, RadialPoint point, long time, long rev)
    {
        if (id != token || phase != Phase.Tracking) return Ignore(id);
        if (!Valid(time, rev) || !RadialMenuHitTest.TryDistance(anchor, point, out var distance)) return Cancel(id);
        last = time;
        activated |= distance >= options.MoveThreshold;
        return new(RadialStatus.Tracking, id, activated ? Candidate(point) : null);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate TryExpire(long id, long time, long rev)
    {
        if (id != token || phase != Phase.Tracking) return Ignore(id);
        if (!Valid(time, rev)) return Cancel(id);
        last = time;
        return new(RadialStatus.Tracking, id);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Cancel(long id)
    {
        if (id != token || phase != Phase.Tracking) return Ignore(id);
        phase = Phase.WaitingForRelease;
        activated = false;
        return new(RadialStatus.Cancelled, id);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Release(long id, RadialPoint point, long time, long rev)
    {
        if (id != token || phase == Phase.Idle) return Ignore(id);
        if (phase == Phase.WaitingForRelease)
        {
            phase = Phase.Idle;
            return new(RadialStatus.Cancelled, id);
        }
        RadialDirection? candidate = null;
        if (Valid(time, rev) && RadialMenuHitTest.TryDistance(anchor, point, out var distance))
        {
            // Release is the final sample, even when no move event was delivered.
            activated |= distance >= options.MoveThreshold;
            if (activated) candidate = Candidate(point);
        }
        phase = Phase.Idle;
        activated = false;
        return candidate is { } d ? new(RadialStatus.Committed, id, d) : new(RadialStatus.Cancelled, id);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal void ResetAfterVerifiedTriggerUp()
    {
        if (phase == Phase.WaitingForRelease) phase = Phase.Idle;
    }
}
