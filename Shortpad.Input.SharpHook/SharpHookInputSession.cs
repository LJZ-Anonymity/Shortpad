using SharpHook;
using SharpHook.Data;
using SharpHook.Providers;
using Shortpad.Platform.Input;

namespace Shortpad.Input.SharpHook;

public sealed class SharpHookInputSession : IGlobalInputSession
{
    private readonly SimpleGlobalHook hook = new();
    private readonly EventHandler<GlobalKeyEvent> keyPressed;
    private readonly EventHandler<GlobalKeyEvent> keyReleased;
    private readonly EventHandler<GlobalMouseEvent> mouseMoved;
    private readonly EventHandler<GlobalMouseEvent> mousePressed;
    private readonly EventHandler<GlobalMouseEvent> mouseReleased;
    private bool disposed;

    public SharpHookInputSession(EventHandler<GlobalKeyEvent> keyPressed,
        EventHandler<GlobalKeyEvent> keyReleased, EventHandler<GlobalMouseEvent> mouseMoved,
        EventHandler<GlobalMouseEvent> mousePressed, EventHandler<GlobalMouseEvent> mouseReleased)
    {
        this.keyPressed = keyPressed;
        this.keyReleased = keyReleased;
        this.mouseMoved = mouseMoved;
        this.mousePressed = mousePressed;
        this.mouseReleased = mouseReleased;
        hook.KeyPressed += OnKeyPressed;
        hook.KeyReleased += OnKeyReleased;
        hook.MouseMoved += OnMouseMoved;
        hook.MouseDragged += OnMouseMoved;
        hook.MousePressed += OnMousePressed;
        hook.MouseReleased += OnMouseReleased;
    }

    private void OnKeyPressed(object? sender, KeyboardHookEventArgs e) => DispatchKey(e, keyPressed);
    private void OnKeyReleased(object? sender, KeyboardHookEventArgs e) => DispatchKey(e, keyReleased);
    private void OnMouseMoved(object? sender, MouseHookEventArgs e) => DispatchMouse(e, mouseMoved);
    private void OnMousePressed(object? sender, MouseHookEventArgs e) => DispatchMouse(e, mousePressed);
    private void OnMouseReleased(object? sender, MouseHookEventArgs e) => DispatchMouse(e, mouseReleased);

    private void DispatchKey(KeyboardHookEventArgs e, EventHandler<GlobalKeyEvent> handler)
    {
        var input = new GlobalKeyEvent(SharpHookInputMap.Key(e.Data.KeyCode), SharpHookInputMap.Modifiers(e.RawEvent.Mask), e.IsEventSimulated);
        handler(this, input);
        if (input.Suppress && Capabilities.CanSuppressEvents) e.SuppressEvent = true;
    }

    private void DispatchMouse(MouseHookEventArgs e, EventHandler<GlobalMouseEvent> handler)
    {
        var input = new GlobalMouseEvent(SharpHookInputMap.Button(e.Data.Button), e.Data.X, e.Data.Y,
            SharpHookInputMap.Modifiers(e.RawEvent.Mask), e.IsEventSimulated);
        handler(this, input);
        if (input.Suppress && Capabilities.CanSuppressEvents) e.SuppressEvent = true;
    }

    public Task Completion { get; private set; } = Task.CompletedTask;
    public InputCapabilities Capabilities { get; private set; }

    public async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnEnabled(object? sender, HookEventArgs args) => enabled.TrySetResult();
        hook.HookEnabled += OnEnabled;
        try
        {
            Capabilities = SharpHookCapabilities.FromFeatures(UioHookProvider.Instance.GetOptionalFeatureSupport());
            Completion = hook.RunAsync();
            await HookStartup.WaitAsync(enabled.Task, Completion, TimeSpan.FromSeconds(5));
        }
        finally { hook.HookEnabled -= OnEnabled; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        hook.MouseMoved -= OnMouseMoved;
        hook.MouseDragged -= OnMouseMoved;
        hook.MousePressed -= OnMousePressed;
        hook.MouseReleased -= OnMouseReleased;
        hook.KeyReleased -= OnKeyReleased;
        hook.KeyPressed -= OnKeyPressed;
        hook.Dispose();
    }
}
