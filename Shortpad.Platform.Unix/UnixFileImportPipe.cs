using System.IO.Pipes;
using System.Text;
using Shortpad.Platform.Files;

namespace Shortpad.Platform.Unix;

public sealed class UnixFileImportPipe : IFileImportListener
{
    private readonly Func<string, bool> accept;
    private readonly string name;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    private Task? server;
    private bool disposed;

    public UnixFileImportPipe(Func<string, bool> accept) : this(accept, PipeName()) { }

    internal UnixFileImportPipe(Func<string, bool> accept, string name)
    {
        this.accept = accept ?? throw new ArgumentNullException(nameof(accept));
        this.name = name;
    }

    private static string PipeName() => $"spfi-{UnixPluginPipe.CurrentUserId():x}";

    public void Start()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            server ??= Task.Run(ServeAsync);
        }
    }

    private async Task ServeAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                UnixPluginPipe.VerifyCurrentUser(pipe);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                await FileImportProtocol.ReceiveAsync(pipe, accept, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or DecoderFallbackException or UnauthorizedAccessException)
            {
                try { await Task.Delay(100, stop.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    public static Task<bool> ForwardAsync(string path, CancellationToken token = default) =>
        ForwardAsync(path, PipeName(), token);

    internal static async Task<bool> ForwardAsync(string path, string name, CancellationToken token)
    {
        if (!FileImportPath.TryNormalize(path, out string normalized)) return false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
            UnixPluginPipe.VerifyCurrentUser(pipe);
            return await FileImportProtocol.SendAsync(pipe, normalized, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        { return false; }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            stop.Cancel();
            if (server is null) stop.Dispose();
            else _ = server.ContinueWith(_ => stop.Dispose(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}
