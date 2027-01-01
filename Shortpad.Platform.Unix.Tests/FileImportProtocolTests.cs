using System.Buffers.Binary;
using System.Text;
using Shortpad.Platform.Files;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class FileImportProtocolTests
{
    [Fact]
    public async Task ProtocolValidatesExistingPathAndAcknowledges()
    {
        string file = Path.GetTempFileName();
        try
        {
            byte[] body = Encoding.UTF8.GetBytes(file);
            byte[] input = new byte[4 + body.Length + 1];
            BinaryPrimitives.WriteInt32LittleEndian(input, body.Length);
            body.CopyTo(input, 4);
            using var stream = new Duplex(input);
            string? received = null;
            await FileImportProtocol.ReceiveAsync(stream, path => { received = path; return true; }, default);
            Assert.Equal(Path.GetFullPath(file), received);
            Assert.Equal(new byte[] { 1 }, stream.Output.ToArray());
            using var client = new Duplex([1]);
            Assert.True(await FileImportProtocol.SendAsync(client, file, default));
            Assert.Equal(body.Length, BinaryPrimitives.ReadInt32LittleEndian(client.Output.ToArray()));
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(131069)]
    public async Task RejectsInvalidLengths(int length)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);
        using var stream = new Duplex(header);
        await FileImportProtocol.ReceiveAsync(stream, _ => throw new Exception(), default);
        Assert.Empty(stream.Output.ToArray());
    }

    [Fact]
    public async Task UnixPipeForwardsAndRejectsBusyTarget()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) return;
        string file = Path.GetTempFileName();
        string name = "spfi-test-" + Guid.NewGuid().ToString("N")[..12];
        string? received = null;
        try
        {
            using var pipe = new UnixFileImportPipe(path =>
            {
                if (received is not null) return false;
                received = path;
                return true;
            }, name);
            pipe.Start();
            Assert.True(await UnixFileImportPipe.ForwardAsync(file, name, default));
            Assert.Equal(Path.GetFullPath(file), received);
            Assert.False(await UnixFileImportPipe.ForwardAsync(file, name, default));
        }
        finally { File.Delete(file); }
    }

    private sealed class Duplex(byte[] input) : Stream
    {
        private readonly MemoryStream reader = new(input);
        public MemoryStream Output { get; } = new();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => reader.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => Output.Write(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { reader.Dispose(); Output.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
