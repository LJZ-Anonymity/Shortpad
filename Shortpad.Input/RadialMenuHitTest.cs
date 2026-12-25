namespace Shortpad.Input
{
    internal readonly record struct RadialPoint(double X, double Y);
    internal enum RadialDirection { N, NE, E, SE, S, SW, W, NW }

    internal static class RadialMenuHitTest
    {
        internal static bool TryDistance(RadialPoint origin, RadialPoint point, out double distance)
        {
            double x = Math.Abs(point.X - origin.X), y = Math.Abs(point.Y - origin.Y);
            double max = Math.Max(x, y), min = Math.Min(x, y);
            distance = max == 0 ? 0 : max * Math.Sqrt(1 + (min / max) * (min / max));
            return double.IsFinite(distance);
        }

        internal static RadialDirection? Hit(RadialPoint origin, RadialPoint point, double deadZone)
        {
            if (!double.IsFinite(deadZone) || deadZone < 0 ||
                !TryDistance(origin, point, out var distance) || distance <= deadZone) return null;
            double angle = Math.Atan2(point.X - origin.X, -(point.Y - origin.Y));
            int sector = (int)Math.Floor(angle / (Math.PI / 4) + 0.5);
            return (RadialDirection)((sector % 8 + 8) % 8);
        }
    }
}