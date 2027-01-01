using Shortpad.Platform.Files;
using Shortpad.Platform.Windows;

namespace Shortpad.Managers.Platform;

internal static class FileImportChannels
{
    internal static IFileImportListener CreateListener(Func<string, bool> accept) => new FileImportPipe(accept);
    internal static Task<bool> ForwardAsync(string path) => FileImportPipe.ForwardAsync(path);
}
