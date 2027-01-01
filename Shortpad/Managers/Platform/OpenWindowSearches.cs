using Shortpad.Platform.Interaction;
using Shortpad.Platform.Windows;

namespace Shortpad.Managers.Platform;

internal static class OpenWindowSearches
{
    internal static IOpenWindowSearch Current { get; } = new WindowsOpenWindowSearch();
}
