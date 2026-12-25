namespace Shortpad.Input;

// A gesture uses the monitor scale captured at its origin, including when it crosses a monitor.
internal readonly record struct RadialCoordinateFrame(RadialPoint PhysicalOrigin, double DpiX, double DpiY,
    long TopologyRevision)
{
    internal bool IsValid => double.IsFinite(PhysicalOrigin.X) && double.IsFinite(PhysicalOrigin.Y) &&
        double.IsFinite(DpiX) && double.IsFinite(DpiY) && DpiX > 0 && DpiY > 0;

    internal bool TryRelativeDip(RadialPoint physical, out RadialPoint relative)
    {
        relative = default;
        if (!IsValid || !double.IsFinite(physical.X) || !double.IsFinite(physical.Y)) return false;
        double x = (physical.X - PhysicalOrigin.X) * (96 / DpiX);
        double y = (physical.Y - PhysicalOrigin.Y) * (96 / DpiY);
        if (!double.IsFinite(x) || !double.IsFinite(y)) return false;
        relative = new(x, y);
        return true;
    }
}
