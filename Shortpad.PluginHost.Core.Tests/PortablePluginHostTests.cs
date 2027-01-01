using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Shortpad.Tests.PluginFixture;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public sealed class PortablePluginHostTests
{
    private static Process StartHost(string module, string pipe, string data, string hash)
    {
        string? dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        var start = new ProcessStartInfo(string.IsNullOrWhiteSpace(dotnet) ? "dotnet" : dotnet)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        string host = Path.Combine(Path.GetDirectoryName(typeof(PortablePluginHostTests).Assembly.Location)!,
            "Shortpad.PluginHost.Portable.dll");
        foreach (string arg in new[] { host,
                     module, pipe, Path.GetDirectoryName(module)!, data, "--verified-sha256", hash,
                     "com.shortpad.tests.verified" })
            start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    [Fact]
    public async Task VerifiedHostHandlesCommandsAndExits()
    {
        string module = typeof(InertPlugin).Assembly.Location;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(module)));
        string pipe = "sp-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string data = Path.Combine(Path.GetTempPath(), "sp-data-" + Guid.NewGuid().ToString("N"));
        using var process = StartHost(module, pipe, data, hash);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            Task connecting = client.ConnectAsync(timeout.Token);
            Task exited = process.WaitForExitAsync(timeout.Token);
            if (await Task.WhenAny(connecting, exited) == exited)
            {
                await exited;
                throw new IOException($"插件宿主提前退出，退出码 {process.ExitCode}。{await process.StandardError.ReadToEndAsync()}");
            }
            await connecting;
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                Assert.Throws<IOException>(() => Shortpad.Platform.Unix.UnixPluginPipe.VerifyServerProcess(client, Environment.ProcessId));
                Shortpad.Platform.Unix.UnixPluginPipe.VerifyServerProcess(client, process.Id);
            }
            using var connection = new HostEnvelopeConnection(client);
            async Task<HostResult> Send(string type, object? payload = null)
            {
                string id = Guid.NewGuid().ToString("N");
                await connection.WriteAsync(new HostEnvelope(id, MessageKind.Request, type,
                    payload is null ? null : JsonSerializer.SerializeToElement(payload))).WaitAsync(timeout.Token);
                var response = HostEnvelopeConnection.Decode((await connection.ReadLineAsync().WaitAsync(timeout.Token))!);
                Assert.Equal(id, response!.RequestId);
                return response.Payload!.Value.Deserialize<HostResult>()!;
            }
            Assert.True((await Send("handshake", new HandshakeRequest(HostProtocol.Version))).Ok);
            Assert.True((await Send("metadata")).Ok);
            var menu = await Send("menu-items");
            Assert.True(menu.Ok);
            Assert.Equal(2, menu.MenuItems!.Count);
            Assert.True((await Send("shutdown")).Ok);
            await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            if (Directory.Exists(data)) Directory.Delete(data, recursive: true);
        }
    }

    [Fact]
    public async Task ChangedImageIsRejectedBeforeCreatingData()
    {
        string module = typeof(InertPlugin).Assembly.Location;
        string pipe = "sp-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string data = Path.Combine(Path.GetTempPath(), "sp-data-" + Guid.NewGuid().ToString("N"));
        using var process = StartHost(module, pipe, data, new string('0', 64));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(2, process.ExitCode);
            Assert.False(Directory.Exists(data));
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            if (Directory.Exists(data)) Directory.Delete(data, recursive: true);
        }
    }
}
