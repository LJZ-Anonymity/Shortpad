using Shortpad.Platform.Interaction;
using Shortpad.Platform.Text;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class TextSnippetRunnerTests
{
    private sealed class Clipboard : ITextClipboard
    {
        public string? Text;
        public Action? OnSet;
        public void SetText(string text) { Text = text; OnSet?.Invoke(); }
    }

    private sealed class Windows : IWindowInteraction
    {
        public readonly WindowIdentity Window = new(12, 34, 56);
        public bool Supported = true, Restored = true, Focused = true, Pasted = true;
        public Action? OnSupports;
        public int Captures, Restores, Pastes;
        public WindowIdentity? CaptureWindow() => Window;
        public TextInputTarget? CaptureTextTarget() { Captures++; return new(Window, 78); }
        public bool TryRestore(TextInputTarget target) { Restores++; return Restored; }
        public bool IsFocused(TextInputTarget target) => Focused;
        public bool SupportsPaste(TextInputTarget target) { OnSupports?.Invoke(); return Supported; }
        public bool TryPaste(TextInputTarget target) { Pastes++; return Pasted; }
    }

    [Fact]
    public async Task CopyDoesNotInspectOrActivateWindows()
    {
        var clipboard = new Clipboard();
        var windows = new Windows();
        Assert.True(await TextSnippetRunner.RunAsync("片段", false, clipboard, windows));
        Assert.Equal("片段", clipboard.Text);
        Assert.Equal(0, windows.Captures + windows.Restores + windows.Pastes);
        Assert.False(await TextSnippetRunner.RunAsync("", false, clipboard, windows));
    }

    [Fact]
    public async Task PasteWaitsForFocusBeforeChangingClipboard()
    {
        var clipboard = new Clipboard();
        var windows = new Windows { Focused = false };
        int waits = 0;
        bool result = await TextSnippetRunner.RunAsync("片段", true, clipboard, windows,
            delay: _ => { Assert.Null(clipboard.Text); waits++; windows.Focused = true; return Task.CompletedTask; });
        Assert.True(result);
        Assert.Equal(1, waits);
        Assert.Equal(1, windows.Pastes);
        Assert.Equal("片段", clipboard.Text);
    }

    [Fact]
    public async Task WrongWindowUnsupportedAndFocusTimeoutDoNotWriteClipboard()
    {
        var clipboard = new Clipboard();
        var windows = new Windows();
        Assert.False(await TextSnippetRunner.RunAsync("片段", true, clipboard, windows, new(99, 34, 56)));
        Assert.Equal(0, windows.Restores);
        windows.Supported = false;
        Assert.False(await TextSnippetRunner.RunAsync("片段", true, clipboard, windows));
        windows.Supported = true;
        windows.Focused = false;
        int waits = 0;
        Assert.False(await TextSnippetRunner.RunAsync("片段", true, clipboard, windows,
            delay: _ => { waits++; return Task.CompletedTask; }));
        Assert.Equal(10, waits);
        Assert.Null(clipboard.Text);
        Assert.Equal(0, windows.Pastes);
    }

    [Fact]
    public async Task FailedRestoreOrPasteReportsFailure()
    {
        var clipboard = new Clipboard();
        var windows = new Windows { Restored = false };
        Assert.False(await TextSnippetRunner.RunAsync("片段", true, clipboard, windows));
        Assert.Null(clipboard.Text);
        windows.Restored = true;
        windows.Pasted = false;
        Assert.False(await TextSnippetRunner.RunAsync("片段", true, clipboard, windows));
        Assert.Equal("片段", clipboard.Text);
    }

    [Fact]
    public async Task CancellationPreventsRestoreAndClipboardWrite()
    {
        using var cancel = new CancellationTokenSource();
        var clipboard = new Clipboard();
        var windows = new Windows { OnSupports = cancel.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TextSnippetRunner.RunAsync("片段", true, clipboard, windows, token: cancel.Token));
        Assert.Equal(0, windows.Restores);
        Assert.Null(clipboard.Text);
    }

    [Fact]
    public async Task CancellationWhileWaitingPreventsPaste()
    {
        using var cancel = new CancellationTokenSource();
        var clipboard = new Clipboard();
        var windows = new Windows { Focused = false };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TextSnippetRunner.RunAsync("片段", true, clipboard, windows,
                delay: _ => { cancel.Cancel(); return Task.CompletedTask; }, token: cancel.Token));
        Assert.Null(clipboard.Text);
        Assert.Equal(0, windows.Pastes);
    }

    [Fact]
    public async Task CancellationAfterClipboardWriteDoesNotPaste()
    {
        using var cancel = new CancellationTokenSource();
        var clipboard = new Clipboard { OnSet = cancel.Cancel };
        var windows = new Windows();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TextSnippetRunner.RunAsync("片段", true, clipboard, windows, token: cancel.Token));
        Assert.Equal("片段", clipboard.Text);
        Assert.Equal(0, windows.Pastes);
    }
}
