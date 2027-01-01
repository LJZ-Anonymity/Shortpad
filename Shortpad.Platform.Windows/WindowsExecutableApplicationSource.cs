using Microsoft.Win32;
using Shortpad.Platform.Applications;

namespace Shortpad.Platform.Windows;

public sealed class WindowsExecutableApplicationSource : IExecutableApplicationSource
{
    public IEnumerable<ExecutableApplication> ReadRegistered()
    {
        string[] names;
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
            names = root?.GetSubKeyNames() ?? [];
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        { return []; }

        var applications = new System.Collections.Concurrent.ConcurrentBag<ExecutableApplication>();
        Parallel.ForEach(names, new ParallelOptions { MaxDegreeOfParallelism = 8 }, name =>
        {
            string? path = ReadRegisteredPath(name);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                applications.Add(new(Path.GetFileNameWithoutExtension(path), path));
        });
        return applications;
    }

    private static string? ReadRegisteredPath(string name)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name);
            return key?.GetValue("") as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        { return null; }
    }

    public IEnumerable<ExecutableApplication> ReadStartMenu()
    {
        foreach (var (name, target) in WindowsStartMenuApplications.Enumerate())
            yield return new(name, target);
    }
}
