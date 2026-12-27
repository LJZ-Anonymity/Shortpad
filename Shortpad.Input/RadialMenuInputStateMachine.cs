using System.Runtime.CompilerServices;
using System;

namespace Shortpad.Input;

internal readonly record struct RadialOptions(double DeadZone, double MoveThreshold, long MaxAgeMs)
{
    internal bool IsValid => double.IsFinite(DeadZone) && double.IsFinite(MoveThreshold)
        && DeadZone >= 0 && MoveThreshold >= DeadZone && MaxAgeMs > 0;
}

internal enum RadialStatus { Ignored, Tracking, Cancelled, Committed }
internal readonly record struct RadialUpdate(RadialStatus Status, long Token, RadialDirection? Direction = null,
    int Ring = 0, bool ExtendedVisible = false)
{
    internal int SlotIndex => Direction is { } direction && Ring is >= 0 and < RadialGeometry.RingCount &&
        (int)direction is >= 0 and < RadialGeometry.Directions ? Ring * RadialGeometry.Directions + (int)direction : -1;
}

// Async hook delivery can lag the physical key state. Polling may cancel a lost release,
// but it must never consume a real queued release or synthesize an execution.
internal sealed class RadialReleaseWatchdog
{
    internal const long GraceMs = 150;
    private long? firstUp;
    internal void Reset() => firstUp = null;
    internal bool Observe(bool isDown, long now)
    {
        if (isDown) { Reset(); return false; }
        firstUp ??= now;
        return now - firstUp.Value >= GraceMs;
    }
}

// Tokens identify physical gesture generations.
internal sealed class RadialMenuInputStateMachine
{
    private enum Phase { Idle, Tracking, WaitingForRelease }
    private readonly RadialOptions options;
    private readonly double diameter;
    private Phase phase;
    private long sequence, token, revision, start, last;
    private uint mask;
    private RadialPoint anchor;
    private bool activated;

    internal RadialMenuInputStateMachine(RadialOptions options, double diameter = 0)
    {
        if (!options.IsValid) throw new ArgumentOutOfRangeException(nameof(options));
        this.options = options;
        this.diameter = diameter;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Begin(RadialPoint point, long timestampMs, long layoutRevision, uint enabledMask, bool allowEmpty = false)
    {
        if (phase != Phase.Idle || timestampMs < 0 || enabledMask == 0 && !allowEmpty ||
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
    private RadialUpdate Selection(RadialStatus status, long id, RadialPoint point)
    {
        int index = diameter > 0 ? RadialGeometry.HitSlot(anchor, point, diameter, options.DeadZone) :
            RadialMenuHitTest.Hit(anchor, point, options.DeadZone) is { } oldDirection ? (int)oldDirection : -1;
        // Pointer events may skip across the outer ring in a single move.
        // Keep it visible beyond its edge, while rejecting out-of-range actions.
        bool extended = diameter > 0 && RadialMenuHitTest.TryDistance(anchor, point, out double distance)
            && distance > RadialGeometry.MiddleRadius * diameter / RadialGeometry.ReferenceDiameter;
        if (index < 0 || (mask & (1u << index)) == 0)
            return new(status == RadialStatus.Committed ? RadialStatus.Cancelled : status, id, ExtendedVisible: extended);
        return new(status, id, (RadialDirection)(index % RadialGeometry.Directions),
            index / RadialGeometry.Directions, extended);
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal RadialUpdate Move(long id, RadialPoint point, long time, long rev)
    {
        if (id != token || phase != Phase.Tracking) return Ignore(id);
        if (!Valid(time, rev) || !RadialMenuHitTest.TryDistance(anchor, point, out var distance)) return Cancel(id);
        last = time;
        activated |= distance >= options.MoveThreshold;
        return activated ? Selection(RadialStatus.Tracking, id, point) : new(RadialStatus.Tracking, id);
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
        RadialUpdate result = new(RadialStatus.Cancelled, id);
        if (Valid(time, rev) && RadialMenuHitTest.TryDistance(anchor, point, out var distance))
        {
            // Release is the final sample, even when no move event was delivered.
            activated |= distance >= options.MoveThreshold;
            if (activated) result = Selection(RadialStatus.Committed, id, point);
        }
        phase = Phase.Idle;
        activated = false;
        return result;
    }

    [MethodImpl(MethodImplOptions.Synchronized)]
    internal void ResetAfterVerifiedTriggerUp()
    {
        if (phase == Phase.WaitingForRelease) phase = Phase.Idle;
    }
}
