using System.Collections.Concurrent;
using Shortpad.Platform.Applications;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Core;
using Windows.Management.Deployment;

namespace Shortpad.Platform.Windows;

public sealed class WindowsStoreApplicationSource : IStoreApplicationSource
{
    private static readonly PackageManager Packages = new();
    private static readonly SemaphoreSlim Throttle = new(4);

    public async Task<IReadOnlyList<StoreApplication>> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = new ConcurrentBag<StoreApplication>();
        var packages = Packages.FindPackagesForUser("").Where(IsValidPackage).ToArray();
        await Task.WhenAll(packages.Select(async package =>
        {
            await Throttle.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var entries = await package.GetAppListEntriesAsync();
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        string id = entry.AppUserModelId;
                        string? name = entry.DisplayInfo?.DisplayName;
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrWhiteSpace(name))
                            result.Add(new(name, id, () => OpenLogoAsync(entry)));
                    }
                    catch (Exception) when (!token.IsCancellationRequested) { }
                }
            }
            catch (Exception) when (!token.IsCancellationRequested) { }
            finally { Throttle.Release(); }
        }));
        token.ThrowIfCancellationRequested();
        return result.ToArray();
    }

    private static bool IsValidPackage(Package package)
    {
        try
        {
            if (package.IsFramework || package.IsResourcePackage || package.IsBundle ||
                string.IsNullOrWhiteSpace(package.DisplayName) ||
                package.DisplayName.Equals(package.Id.Name, StringComparison.OrdinalIgnoreCase) ||
                package.IsDevelopmentMode) return false;
            string name = package.Id.Name;
            return !new[] { "Microsoft.VCLibs", "Microsoft.NET.", "Microsoft.UI.Xaml",
                "Microsoft.Services.Store.Engagement", "Microsoft.WindowsAppRuntime", "Microsoft.WinJS" }
                .Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    private static async Task<Stream?> OpenLogoAsync(AppListEntry entry)
    {
        try
        {
            using var randomAccess = await entry.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(400, 400)).OpenReadAsync();
            using var source = randomAccess.AsStream();
            var copy = new MemoryStream();
            try
            {
                await source.CopyToAsync(copy).ConfigureAwait(false);
                copy.Position = 0;
                return copy;
            }
            catch { copy.Dispose(); throw; }
        }
        catch { return null; }
    }
}
