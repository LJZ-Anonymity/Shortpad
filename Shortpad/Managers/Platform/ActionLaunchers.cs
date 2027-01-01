using Shortpad.Contracts.Launching;
using Shortpad.Helpers.Platform;
using Shortpad.Platform.Windows.Launching;

namespace Shortpad.Managers.Platform;

internal static class ActionLaunchers
{
    internal static IActionLauncher Current { get; } = new ProcessActionLauncher(AppPathHelper.TempDataFolder);
}
