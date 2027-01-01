using System.IO.Pipes;

namespace Shortpad.Platform.Plugins;

public static class PluginHostPipeConnector
{
    public static async Task<NamedPipeClientStream> ConnectAsync(
        Func<NamedPipeClientStream> createClient,
        Action<NamedPipeClientStream> verifyPeer,
        Func<bool> hostExited,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createClient);
        ArgumentNullException.ThrowIfNull(verifyPeer);
        ArgumentNullException.ThrowIfNull(hostExited);
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        var client = createClient();
        try
        {
            if (hostExited()) throw new IOException("插件宿主已退出。");
            try
            {
                while (true)
                {
                    if (hostExited()) throw new IOException("插件宿主已退出。");
                    try
                    {
                        await client.ConnectAsync(200, deadline.Token).ConfigureAwait(false);
                        break;
                    }
                    catch (TimeoutException) { }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("连接插件宿主超时。");
            }
            if (hostExited()) throw new IOException("插件宿主已退出。");
            verifyPeer(client);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}
