using Shortpad.Platform.Launching;
using Shortpad.Contracts.Models;
using System.Diagnostics;

namespace Shortpad.Services.Actions;

internal static class CommandActionRunner
{
    internal static bool IsValid(string? command) => TerminalCommand.IsValid(command);

    internal static async Task RunAsync(ButtonData data)
    {
        bool admin = bool.TryParse(data.Data1, out bool elevated) && elevated;
        var info = TerminalCommand.Create(data.Location ?? "", admin);
        using var process = await Task.Run(() => Process.Start(info))
            ?? throw new InvalidOperationException("终端进程未启动。");
    }
}