using System.Diagnostics;
using System.IO;
using Xunit;

namespace Shortpad.Tests.Navigation;

public sealed class DesktopNavigationFactAttribute : FactAttribute
{
    public DesktopNavigationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SHORTPAD_RUN_UI_TESTS") != "1")
            Skip = "Set SHORTPAD_RUN_UI_TESTS=1 to run the desktop window check.";
    }
}

public class SettingsNavigationSmokeTests
{
    [DesktopNavigationFact]
    public async Task SettingsWindowRestoresAndRemembersPages()
    {
        // WPF owns one Application per process, so run the window in the test executable.
        // Stage the executable so its settings.ini and database cannot affect other tests.
        string stage = Path.Combine(Path.GetTempPath(), "Shortpad-navigation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory))
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension is ".dll" or ".exe" or ".json" or ".config")
                    File.Copy(file, Path.Combine(stage, Path.GetFileName(file)));
            }
            string runtimes = Path.Combine(AppContext.BaseDirectory, "runtimes");
            if (Directory.Exists(runtimes)) CopyDirectory(runtimes, Path.Combine(stage, "runtimes"));

            var start = new ProcessStartInfo(Path.Combine(stage, "Shortpad.Tests.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add("--navigation-smoke");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start UI check.");
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw new TimeoutException("Settings window check exceeded 60 seconds.");
            }
            string output = await stdout;
            string error = await stderr;
            Assert.True(process.ExitCode == 0, $"Exit {process.ExitCode}\n{output}\n{error}");
            Assert.Contains("PASS restore", output);
            foreach (string name in new[] { "appearance-light.png", "appearance-dark.png" })
                File.Copy(Path.Combine(stage, name), Path.Combine(AppContext.BaseDirectory, name), overwrite: true);

            File.Copy(Path.Combine(stage, "settings-preview.png"),
                Path.Combine(AppContext.BaseDirectory, "settings-preview.png"), overwrite: true);
        }
        finally
        {
            Directory.Delete(stage, recursive: true);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (string directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }
}
