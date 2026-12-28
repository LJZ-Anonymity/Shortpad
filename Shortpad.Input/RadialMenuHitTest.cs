namespace Shortpad.Input
{
    internal readonly record struct RadialPoint(double X, double Y);
    internal enum RadialDirection { N, NE, E, SE, S, SW, W, NW }

    /// <summary>轮盘半径为 3 环×8 方向共 24 个槽位，几何计算以 370 为参考直径等比例缩放。</summary>
    internal static class RadialGeometry
    {
        internal const int RingCount = 3, Directions = 8, SlotCount = RingCount * Directions;
        internal const double ReferenceDiameter = 370, CenterRadius = 12, InnerRadius = 75, MiddleRadius = 120, OuterRadius = 180;
        internal static double Radius(int boundary) => boundary switch
        {
            0 => CenterRadius, 1 => InnerRadius, 2 => MiddleRadius, 3 => OuterRadius,
            _ => throw new ArgumentOutOfRangeException(nameof(boundary))
        };
        internal static int HitSlot(RadialPoint origin, RadialPoint point, double diameter, double deadZone = 0)
        {
            if (!double.IsFinite(diameter) || diameter <= 0 || !double.IsFinite(deadZone) || deadZone < 0 ||
                !RadialMenuHitTest.TryDistance(origin, point, out var distance)) return -1;
            double scale = diameter / ReferenceDiameter;
            // 中心死区至少覆盖最内环的圆心区域，避免指针落在中心时误选方向。
            var direction = RadialMenuHitTest.Hit(origin, point, Math.Max(deadZone, CenterRadius * scale));
            if (direction is null || distance > OuterRadius * scale) return -1;
            int ring = distance <= InnerRadius * scale ? 0 : distance <= MiddleRadius * scale ? 1 : 2;
            return ring * Directions + (int)direction.Value;
        }
    }

    internal static class RadialMenuHitTest
    {
        internal static bool TryDistance(RadialPoint origin, RadialPoint point, out double distance)
        {
            double x = Math.Abs(point.X - origin.X), y = Math.Abs(point.Y - origin.Y);
            double max = Math.Max(x, y), min = Math.Min(x, y);
            // 先提取较大分量，减少平方和溢出/下溢的可能性。
            distance = max == 0 ? 0 : max * Math.Sqrt(1 + (min / max) * (min / max));
            return double.IsFinite(distance);
        }

        internal static RadialDirection? Hit(RadialPoint origin, RadialPoint point, double deadZone)
        {
            if (!double.IsFinite(deadZone) || deadZone < 0 ||
                !TryDistance(origin, point, out var distance) || distance <= deadZone) return null;
            // 以正上方为 0°，顺时针每 45° 一个方向；负角度取模后归一化到 0..7。
            double angle = Math.Atan2(point.X - origin.X, -(point.Y - origin.Y));
            int sector = (int)Math.Floor(angle / (Math.PI / 4) + 0.5);
            return (RadialDirection)((sector % 8 + 8) % 8);
        }
    }
}