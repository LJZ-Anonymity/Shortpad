using Shortpad.Helpers.Common;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

public sealed class AppLogReaderTests
{
    [Fact]
    public void ReadsNewestFirstAndPreservesExceptionLines()
    {
        string dir = Path.Combine(Path.GetTempPath(), "shortpad-log-reader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Shortpad.log");
            File.WriteAllText(path + ".1", "[2026-12-01 10:00:00.000] [INFO] 旧记录\n");
            File.WriteAllText(path, "[2026-12-02 10:00:00.000] [WARN] 警告\n" +
                "[2026-12-02 10:01:00.000] [ERROR] 故障\n   at Example()\n");
            var result = AppLogReader.Read(path);
            Assert.Equal(0, result.UnreadableFiles);
            Assert.Equal(3, result.Entries.Count);
            Assert.Equal("ERROR", result.Entries[0].Level);
            Assert.Contains("at Example()", result.Entries[0].Message);
            Assert.Equal("WARN", result.Entries[1].Level);
            Assert.Equal("旧记录", result.Entries[2].Message);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void MissingFilesAreEmptyAndCancellationIsHonored()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "Shortpad.log");
        Assert.Empty(AppLogReader.Read(path).Entries);
        Assert.Throws<OperationCanceledException>(() => AppLogReader.Read(path, new CancellationToken(true)));
    }
}
