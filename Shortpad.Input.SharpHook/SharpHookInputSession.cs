using SharpHook;
using Shortpad.Platform.Input;

namespace Shortpad.Input.SharpHook;

public sealed class SharpHookInputSession : IGlobalInputSession
{
    private readonly SimpleGlobalHook hook = new();
    private readonly EventHandler<KeyboardHookEventArgs> keyPressed;
    private readonly EventHandler<KeyboardHookEventArgs> keyReleased;
    private readonly EventHandler<MouseHookEventArgs> mouseMoved;
    private readonly EventHandler<MouseHookEventArgs> mousePressed;
    private readonly EventHandler<MouseHookEventArgs> mouseReleased;
    private bool disposed;

    public SharpHookInputSession(EventHandler<KeyboardHookEventArgs> keyPressed,
        EventHandler<KeyboardHookEventArgs> keyReleased, EventHandler<MouseHookEventArgs> mouseMoved,
        EventHandler<MouseHookEventArgs> mousePressed, EventHandler<MouseHookEventArgs> mouseReleased)
    {
        this.keyPressed = keyPressed;
        this.keyReleased = keyReleased;
        this.mouseMoved = mouseMoved;
        this.mousePressed = mousePressed;
        this.mouseReleased = mouseReleased;
        hook.KeyPressed += keyPressed;
        hook.KeyReleased += keyReleased;
        hook.MouseMoved += mouseMoved;
        hook.MouseDragged += mouseMoved;
        hook.MousePressed += mousePressed;
        hook.MouseReleased += mouseReleased;
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    public async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnEnabled(object? sender, HookEventArgs args) => enabled.TrySetResult();
        hook.HookEnabled += OnEnabled;
        try
        {
            Completion = hook.RunAsync();
            await HookStartup.WaitAsync(enabled.Task, Completion, TimeSpan.FromSeconds(5));
        }
        finally { hook.HookEnabled -= OnEnabled; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        hook.MouseMoved -= mouseMoved;
        hook.MouseDragged -= mouseMoved;
        hook.MousePressed -= mousePressed;
        hook.MouseReleased -= mouseReleased;
        hook.KeyReleased -= keyReleased;
        hook.KeyPressed -= keyPressed;
        hook.Dispose();
    }
}
