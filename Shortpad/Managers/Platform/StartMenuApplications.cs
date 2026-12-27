using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Shortpad.Managers.Platform;

// Read shortcuts without resolving or launching them. Only plain executable
// targets are indexed, so shortcut arguments are never silently discarded.
internal static class StartMenuApplications
{
    internal static IEnumerable<(string Name, string Target)> Enumerate()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
        {
            string root = Environment.GetFolderPath(folder);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out string? directory))
            {
                string[] links, children;
                try
                {
                    links = Directory.GetFiles(directory, "*.lnk");
                    children = Directory.GetDirectories(directory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                foreach (string child in children)
                {
                    try { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Push(child); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                foreach (string link in links)
                    if (TryRead(link, out string? target))
                        yield return (Path.GetFileNameWithoutExtension(link), target!);
            }
        }
    }

    internal static bool TryRead(string link, out string? target)
    {
        target = null;
        object? instance = null;
        try
        {
            instance = new ShellLink();
            var shell = (IShellLinkW)instance;
            ((IPersistFile)instance).Load(link, 0);
            var path = new StringBuilder(32768);
            var arguments = new StringBuilder(32768);
            shell.GetPath(path, path.Capacity, 0, 4); // SLGP_RAWPATH, no resolution UI
            shell.GetArguments(arguments, arguments.Capacity);
            string candidate = Environment.ExpandEnvironmentVariables(path.ToString());
            if (arguments.Length != 0 || !Path.IsPathFullyQualified(candidate) ||
                !string.Equals(Path.GetExtension(candidate), ".exe", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(candidate)) return false;
            target = Path.GetFullPath(candidate);
            return true;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        { return false; }
        finally { if (instance != null && Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int count, nint findData, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int count);
    }
}
