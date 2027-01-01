using Shortpad.Platform.Interaction;
using Shortpad.Platform.Windows;

namespace Shortpad.Managers.Platform;

internal static class WindowInteractions
{
    internal static IWindowInteraction Current { get; } = new WindowsWindowInteraction();
}
