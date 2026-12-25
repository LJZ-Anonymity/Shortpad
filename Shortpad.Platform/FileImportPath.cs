using System.Text;

namespace Shortpad.Platform.Files;

public static class FileImportPath
{
    public const int MaxCharacters = 32767;

    public static bool TryNormalize(string? input, out string path)
    {
        path = "";
        if (string.IsNullOrWhiteSpace(input) || input.Length > MaxCharacters ||
            input.IndexOfAny(['\0', '"', '\r', '\n']) >= 0 || !Path.IsPathFullyQualified(input) ||
            input.StartsWith(@"\\.\", StringComparison.Ordinal) || input.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
        try
        {
            path = Path.GetFullPath(input);
            return Path.GetFileName(path).Length > 0;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    public static bool TryParseArguments(string[] args, out string? path)
    {
        path = null;
        if (args.Length == 0 || args[0] != "--add-file") return true;
        if (args.Length != 2 || !TryNormalize(args[1], out string normalized)) return false;
        path = normalized;
        return true;
    }
}
