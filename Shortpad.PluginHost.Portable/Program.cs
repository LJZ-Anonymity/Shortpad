using System.Collections.Concurrent;
using System.IO.Pipes;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.PluginHost.Core;

namespace Shortpad.PluginHost.Portable;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 7 || args[4] != "--verified-sha256" ||
            !HostProtocol.IsValidPluginId(args[6]) || !ValidPipeName(args[1]) ||
            !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[2]) ||
            !Path.IsPathFullyQualified(args[3]) || !Directory.Exists(args[2]))
            return 1;

        var context = new VerifiedManagedPluginLoadContext(
            [Path.GetDirectoryName(typeof(object).Assembly.Location)!]);
        try
        {
            var module = VerifiedPluginLoader.Load(args[0], args[2], args[5], args[6], context);
            string data = HostProtocol.GetPluginDataDirectory(args[3], module.Id);
            Directory.CreateDirectory(data);
            var host = new PluginHostContext(module.Id, data, new ConcurrentQueue<ToastEvent>());
            using var pipe = new NamedPipeServerStream(args[1], PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            await PluginHostRuntime.RunAsync(pipe, module, host, work => work()).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException) { return 3; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            UnauthorizedAccessException or VerifiedPluginLoadException or BadImageFormatException)
        {
            Console.Error.WriteLine("插件宿主无法加载或连接。");
            return 2;
        }
        finally { context.Unload(); }
    }

    private static bool ValidPipeName(string name) =>
        name.Length == 25 && name.StartsWith("sp-", StringComparison.Ordinal) &&
        name.AsSpan(3).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_") < 0;
}
