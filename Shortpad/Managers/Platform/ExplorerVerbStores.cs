using Shortpad.Platform.Files;
using Shortpad.Platform.Windows;

namespace Shortpad.Managers.Platform;

internal static class ExplorerVerbStores
{
    internal static IExplorerVerbStore Create() => new WindowsExplorerVerbStore();
}
