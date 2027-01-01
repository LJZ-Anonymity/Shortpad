using System.Buffers.Binary;
using System.Text;

namespace Shortpad.Platform.Files;

public static class FileImportProtocol
{
    private static readonly UTF8Encoding Encoding = new(false, true);
    private const int MaxBytes = FileImportPath.MaxCharacters * 4;

    public static async Task ReceiveAsync(Stream stream, Func<string, bool> accept, CancellationToken token,
        Action<bool>? onAccepted = null)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size is <= 0 or > MaxBytes) return;
        byte[] body = new byte[size];
        await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        bool accepted = FileImportPath.TryNormalize(Encoding.GetString(body), out string path) &&
            File.Exists(path) && accept(path);
        onAccepted?.Invoke(accepted);
        await stream.WriteAsync(new byte[] { accepted ? (byte)1 : (byte)0 }, token).ConfigureAwait(false);
        byte[] receipt = new byte[1];
        await stream.ReadExactlyAsync(receipt, token).ConfigureAwait(false);
    }

    public static async Task<bool> SendAsync(Stream stream, string path, CancellationToken token)
    {
        if (!FileImportPath.TryNormalize(path, out string normalized)) return false;
        byte[] body = Encoding.GetBytes(normalized);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
        byte[] response = new byte[1];
        await stream.ReadExactlyAsync(response, token).ConfigureAwait(false);
        await stream.WriteAsync(new byte[] { 1 }, token).ConfigureAwait(false);
        return response[0] == 1;
    }
}
