using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Plugins.Marketplace;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class PluginIconDecoderTests
{
    [Fact]
    public void SelectsLargestNativeIcoFrame()
    {
        WpfTestHost.Run(() =>
        {
            static byte[] Png(int size, byte red)
            {
                var pixels = new byte[size * size * 4];
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    pixels[i + 2] = red;
                    pixels[i + 3] = 255;
                }
                var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = new MemoryStream();
                encoder.Save(output);
                return output.ToArray();
            }
            byte[][] frames = [Png(16, 20), Png(64, 240)];
            using var ico = new MemoryStream();
            using (var writer = new BinaryWriter(ico, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)frames.Length);
                int offset = 6 + 16 * frames.Length;
                for (int i = 0; i < frames.Length; i++)
                {
                    byte size = (byte)(i == 0 ? 16 : 64);
                    writer.Write(size);
                    writer.Write(size);
                    writer.Write((ushort)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write(frames[i].Length);
                    writer.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var frame in frames) writer.Write(frame);
            }
            var decoded = PluginIconDecoder.Decode(ico.ToArray());
            Assert.Equal(64, decoded.PixelWidth);
            Assert.Equal(64, decoded.PixelHeight);
            Assert.True(decoded.IsFrozen);
        });
    }
}
