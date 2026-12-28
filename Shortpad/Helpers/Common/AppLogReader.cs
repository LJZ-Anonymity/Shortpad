using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Shortpad.Helpers.Common;

internal sealed record AppLogEntry(string Timestamp, string Level, string Message);
internal sealed record AppLogReadResult(IReadOnlyList<AppLogEntry> Entries, int UnreadableFiles);

internal static class AppLogReader
{
    private const int TailBytes = 512 * 1024;
    private const int MaxEntries = 1000;
    private const int MaxMessageChars = 16384;
    private static readonly Regex Header = new(@"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3})\] \[(INFO|WARN|ERROR)\] ?(.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static AppLogReadResult Read(string currentFile, CancellationToken token = default)
    {
        var entries = new List<AppLogEntry>();
        int errors = 0;
        // Read newest files first; rotation order is independent of clock changes.
        for (int index = 0; index <= 3 && entries.Count < MaxEntries; index++)
        {
            token.ThrowIfCancellationRequested();
            string path = index == 0 ? currentFile : $"{currentFile}.{index}";
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                bool partial = stream.Length > TailBytes;
                if (partial) stream.Seek(-TailBytes, SeekOrigin.End);
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                if (partial) reader.ReadLine();
                var fileEntries = new List<AppLogEntry>();
                string? timestamp = null, level = null;
                var message = new StringBuilder();
                void Finish()
                {
                    if (timestamp != null) fileEntries.Add(new(timestamp, level!, message.ToString().TrimEnd()));
                    message.Clear();
                }
                while (reader.ReadLine() is { } line)
                {
                    token.ThrowIfCancellationRequested();
                    var match = Header.Match(line);
                    if (match.Success)
                    {
                        Finish();
                        timestamp = match.Groups[1].Value;
                        level = match.Groups[2].Value;
                        message.Append(match.Groups[3].Value.AsSpan(0, Math.Min(match.Groups[3].Length, MaxMessageChars)));
                    }
                    else if (timestamp != null && message.Length < MaxMessageChars)
                    {
                        message.Append('\n');
                        message.Append(line.AsSpan(0, Math.Min(line.Length, MaxMessageChars - message.Length)));
                    }
                }
                Finish();
                for (int i = fileEntries.Count - 1; i >= 0 && entries.Count < MaxEntries; i--) entries.Add(fileEntries[i]);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { errors++; }
            catch (UnauthorizedAccessException) { errors++; }
        }
        return new(entries, errors);
    }
}
