namespace Shortpad.Helpers.UI;

internal static class HorizontalDragScroll
{
    // Distance per 40 ms tick, in DIPs. The inner edge starts slowly.
    internal static double NextOffset(double x, double width, double offset, double maximum)
    {
        if (!double.IsFinite(x + width + offset + maximum) || width <= 0 ||
            x < 0 || x > width || maximum <= 0) return offset;
        double zone = Math.Min(40, width / 4);
        double strength = x < zone ? -(zone - x) / zone :
            x > width - zone ? (x - (width - zone)) / zone : 0;
        double delta = Math.Sign(strength) * (2 + 14 * strength * strength);
        return strength == 0 ? offset : Math.Clamp(offset + delta, 0, maximum);
    }
}
