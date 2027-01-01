using Shortpad.Platform.Applications;
using Shortpad.Platform.Windows;

namespace Shortpad.Managers.Platform;

internal static class ExecutableApplicationSources
{
    internal static IExecutableApplicationSource Current { get; } = new WindowsExecutableApplicationSource();
}
