using Shortpad.Helpers.Common;
using Shortpad.Input;
using Xunit;

namespace Shortpad.Tests;

public sealed class InputRoutingTests
{
    [Fact]
    public void LongPressAndMove_AreScopedToThePressedButton()
    {
        var options = new LegacyTriggerOptions(false, true, false, true, false, false, false, false, false);
        Assert.True(LegacyTriggerPolicy.MouseLongPressEnabled(TriggerMouseButton.Middle, options));
        Assert.False(LegacyTriggerPolicy.MouseLongPressEnabled(TriggerMouseButton.Right, options));
        Assert.Equal(MouseDownDecision.PrepareWithMoveTimer, LegacyTriggerPolicy.MouseDown(TriggerMouseButton.Right, options));
        options = options with { RightLong = true };
        Assert.True(LegacyTriggerPolicy.MouseLongPressEnabled(TriggerMouseButton.Right, options));
    }

    [Fact]
    public void WindowContext_IsDeniedUntilPublished_AndInvalidationClearsIdentity()
    {
        var store = new WindowContextSnapshotStore();
        IWindowContextSource source = store;
        Assert.False(source.Read().Allowed);
        var snapshot = new WindowContextSnapshot(123, 7, true, "scene");
        store.Publish(snapshot);
        Assert.Same(snapshot, source.Read());
        store.Invalidate(8);
        Assert.Equal(new WindowContextSnapshot(0, 8, false, null), source.Read());
    }

    [Fact]
    public void LegacyDecisions_MatchPreviousBranches_ForAllSettings()
    {
        for (int bits = 0; bits < 512; bits++)
        {
            bool B(int n) => (bits & (1 << n)) != 0;
            var o = new LegacyTriggerOptions(B(0), B(1), B(2), B(3), B(4), B(5), B(6), B(7), B(8));
            foreach (var button in Enum.GetValues<TriggerMouseButton>())
            {
                var expected = button switch
                {
                    TriggerMouseButton.Right when B(3) => MouseDownDecision.PrepareWithMoveTimer,
                    TriggerMouseButton.Right when B(2) => MouseDownDecision.PrepareWithTimer,
                    TriggerMouseButton.Middle when B(0) => MouseDownDecision.Prepare,
                    TriggerMouseButton.Middle when B(1) => MouseDownDecision.PrepareWithTimer,
                    TriggerMouseButton.X1 when B(4) => MouseDownDecision.Prepare,
                    TriggerMouseButton.X2 when B(5) => MouseDownDecision.Prepare,
                    _ => MouseDownDecision.None
                };
                Assert.Equal(expected, LegacyTriggerPolicy.MouseDown(button, o));
                bool click = button == TriggerMouseButton.Middle && B(0) ||
                    button == TriggerMouseButton.X1 && B(4) || button == TriggerMouseButton.X2 && B(5);
                Assert.Equal(click, LegacyTriggerPolicy.IsOutsideTrigger(button, o));
                Assert.Equal(click, LegacyTriggerPolicy.MouseRelease(button, o, 500, 500));
                Assert.False(LegacyTriggerPolicy.MouseRelease(button, o, 501, 500));
                Assert.Equal(button == TriggerMouseButton.Right && B(7) || button == TriggerMouseButton.Middle && B(8),
                    LegacyTriggerPolicy.CtrlMouseToggle(button, true, o));
                Assert.False(LegacyTriggerPolicy.CtrlMouseToggle(button, false, o));
            }
            Assert.Equal(B(6) || B(7) || B(8), LegacyTriggerPolicy.PrepareOnCtrl(true, true, o));
            Assert.False(LegacyTriggerPolicy.PrepareOnCtrl(true, false, o));
            Assert.Equal(B(6), LegacyTriggerPolicy.CtrlRelease(true, false, o, 500, 500));
            Assert.False(LegacyTriggerPolicy.CtrlRelease(true, true, o, 500, 500));
            Assert.False(LegacyTriggerPolicy.CtrlRelease(true, false, o, 501, 500));
        }
        Assert.True(LegacyTriggerPolicy.LongPress(500, 500));
        Assert.False(LegacyTriggerPolicy.MouseMoved(20, 20));
        Assert.True(LegacyTriggerPolicy.MouseMoved(21, 20));
    }

    private static readonly RadialRouteContext Context = new(true, true, false, 42, 1, 255);
    private static RoutedInput E(InputEdge edge, int key = 42, double x = 0, double y = 0, long time = 10, bool injected = false)
        => new(edge, key, new(x, y), time, injected);
    private static RadialInputRouter Router() => new(new(12, 20, 1000));

    [Fact]
    public void OnlyOwnedPhysicalEdgesAreSuppressed_AndCommitOnce()
    {
        var r = Router();
        Assert.True(r.Route(E(InputEdge.Down, 7), Context).ForwardToLegacy);
        Assert.True(r.Route(E(InputEdge.Down, injected: true), Context).ForwardToLegacy);
        var begin = r.Route(E(InputEdge.Down), Context);
        Assert.True(begin.SuppressPhysical);
        Assert.Equal(RadialStatus.Tracking, begin.Update.Status);
        Assert.True(r.Route(E(InputEdge.Down), Context).SuppressPhysical);
        Assert.True(r.Route(E(InputEdge.Up, injected: true), Context).ForwardToLegacy);
        Assert.True(r.Route(E(InputEdge.Move, 0, 30), Context).ForwardToLegacy);
        Assert.True(r.Route(E(InputEdge.Up, 7), Context).ForwardToLegacy);
        var end = r.Route(E(InputEdge.Up, x: 30), Context);
        Assert.True(end.SuppressPhysical);
        Assert.Equal(RadialStatus.Committed, end.Update.Status);
        Assert.Equal(RadialDirection.E, end.Update.Direction);
        Assert.True(r.Route(E(InputEdge.Up), Context).ForwardToLegacy);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void DisabledBlockedOrConflictingTriggerIsNeverCaptured(bool enabled, bool allowed, bool conflict)
    {
        var r = Router();
        var result = r.Route(E(InputEdge.Down), Context with { Enabled = enabled, Allowed = allowed, ConflictsWithLegacy = conflict });
        Assert.True(result.ForwardToLegacy);
        Assert.False(result.SuppressPhysical);
    }

    [Fact]
    public void CancellationKeepsOwnershipUntilPhysicalRelease()
    {
        var r = Router();
        r.Route(E(InputEdge.Down), Context);
        Assert.Equal(RadialStatus.Cancelled, r.Route(E(InputEdge.Cancel, 0), Context).Update.Status);
        Assert.True(r.Route(E(InputEdge.Down), Context).SuppressPhysical);
        var end = r.Route(E(InputEdge.Up, x: 50), Context);
        Assert.True(end.SuppressPhysical);
        Assert.Equal(RadialStatus.Cancelled, end.Update.Status);
        Assert.Equal(RadialStatus.Tracking, r.Route(E(InputEdge.Down), Context).Update.Status);
        r.ResetAfterVerifiedTriggerUp();
        Assert.True(r.Route(E(InputEdge.Up), Context).ForwardToLegacy);
    }

    [Fact]
    public void RevisionTimeoutAndPermissionChangesCancelWithoutCommit()
    {
        foreach (var context in new[] { Context with { Revision = 2 }, Context with { Allowed = false } })
        {
            var r = Router();
            r.Route(E(InputEdge.Down), Context);
            Assert.Equal(RadialStatus.Cancelled, r.Route(E(InputEdge.Up, x: 50), context).Update.Status);
        }
        var expired = Router();
        expired.Route(E(InputEdge.Down), Context);
        Assert.Equal(RadialStatus.Cancelled, expired.Route(E(InputEdge.Tick, 0, time: 1010), Context).Update.Status);
        Assert.Equal(RadialStatus.Cancelled, expired.Route(E(InputEdge.Up, x: 50, time: 1011), Context).Update.Status);
    }
}
