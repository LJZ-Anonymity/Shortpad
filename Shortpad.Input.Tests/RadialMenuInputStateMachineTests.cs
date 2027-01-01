using System;
using System.Linq;
using System.Threading.Tasks;
using Shortpad.Input;
using Xunit;

namespace Shortpad.Input.Tests;

public class RadialMenuInputStateMachineTests
{
    private static RadialMenuInputStateMachine Create() => new(new(12, 20, 100));

    [Fact]
    public void OptionsAndBeginValidation()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RadialMenuInputStateMachine(new(21, 20, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RadialMenuInputStateMachine(new(double.NaN, 20, 1)));
        var m = Create();
        Assert.Equal(RadialStatus.Ignored, m.Begin(default, -1, 1, 255).Status);
        Assert.Equal(RadialStatus.Ignored, m.Begin(default, 0, 1, 0).Status);
        Assert.Equal(RadialStatus.Ignored, m.Begin(new(double.NaN, 0), 0, 1, 1).Status);
    }

    [Fact]
    public void EmptyLayoutCanOpenWhenExplicitlyAllowedButCannotCommit()
    {
        var machine = Create();
        var begin = machine.Begin(default, 0, 1, 0, allowEmpty: true);
        Assert.Equal(RadialStatus.Tracking, begin.Status);
        Assert.Null(machine.Move(begin.Token, new(30, 0), 1, 1).Direction);
        Assert.Equal(RadialStatus.Cancelled, machine.Release(begin.Token, new(30, 0), 2, 1).Status);
    }

    [Fact]
    public void ActivationAndReleasePosition()
    {
        var m = Create();
        long t = m.Begin(default, 0, 1, 255).Token;
        Assert.Null(m.Move(t, new(15, 0), 1, 1).Direction);
        Assert.Equal(RadialDirection.E, m.Move(t, new(20, 0), 2, 1).Direction);
        Assert.Null(m.Move(t, default, 3, 1).Direction);
        Assert.Equal(RadialDirection.N, m.Release(t, new(0, -15), 4, 1).Direction);
        Assert.Equal(RadialStatus.Ignored, m.Release(t, new(20, 0), 5, 1).Status);
    }

    [Fact]
    public void DisabledAndCenterCancel()
    {
        var m = Create();
        long t = m.Begin(default, 0, 1, 1).Token;
        Assert.Equal(RadialStatus.Cancelled, m.Release(t, new(30, 0), 1, 1).Status);
        t = m.Begin(default, 2, 1, 255).Token;
        m.Move(t, new(30, 0), 3, 1);
        Assert.Equal(RadialStatus.Cancelled, m.Release(t, default, 4, 1).Status);
    }

    [Theory]
    [InlineData(101, 1)]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    public void InvalidMoveLatches(long time, long revision)
    {
        var m = Create();
        long t = m.Begin(default, 1, 1, 255).Token;
        Assert.Equal(RadialStatus.Cancelled, m.Move(t, new(30, 0), time, revision).Status);
        Assert.Equal(RadialStatus.Ignored, m.Begin(default, 3, 1, 255).Status);
        Assert.Equal(RadialStatus.Cancelled, m.Release(t, new(30, 0), 4, 1).Status);
        long next = m.Begin(default, 5, 1, 255).Token;
        Assert.True(next > t);
        Assert.Equal(RadialStatus.Ignored, m.Cancel(t).Status);
        Assert.Equal(RadialStatus.Ignored, m.Move(t, default, 6, 1).Status);
        Assert.Equal(RadialStatus.Ignored, m.Release(t, default, 6, 1).Status);
    }

    [Fact]
    public void ExpireCancelAndVerifiedReset()
    {
        var m = Create();
        long t = m.Begin(default, 0, 1, 255).Token;
        Assert.Equal(RadialStatus.Tracking, m.TryExpire(t, 99, 1).Status);
        Assert.Equal(RadialStatus.Cancelled, m.TryExpire(t, 100, 1).Status);
        m.ResetAfterVerifiedTriggerUp();
        t = m.Begin(default, 101, 1, 255).Token;
        Assert.Equal(RadialStatus.Cancelled, m.Cancel(t).Status);
        Assert.Equal(RadialStatus.Ignored, m.Begin(default, 102, 1, 255).Status);
    }

    [Fact]
    public void ConcurrentReleaseCommitsOnce()
    {
        var m = Create();
        long t = m.Begin(default, 0, 1, 255).Token;
        var results = Enumerable.Range(0, 32).AsParallel()
            .Select(_ => m.Release(t, new(30, 0), 1, 1)).ToArray();
        Assert.Single(results, r => r.Status == RadialStatus.Committed);
    }
}
