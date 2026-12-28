namespace Shortpad.Helpers.UI;

internal static class ViewportDragScroll
{
    // Distance per 40 ms tick, in DIPs. The inner edge starts slowly.
    internal static double NextOffset(double position, double extent, double offset, double maximum)
    {
        if (!double.IsFinite(position + extent + offset + maximum) || extent <= 0 ||
            position < 0 || position > extent || maximum <= 0) return offset;
        double zone = Math.Min(40, extent / 4);
        double strength = position < zone ? -(zone - position) / zone :
            position > extent - zone ? (position - (extent - zone)) / zone : 0;
        double delta = Math.Sign(strength) * (2 + 14 * strength * strength);
        return strength == 0 ? offset : Math.Clamp(offset + delta, 0, maximum);
    }
}
