using SharpHook.Data;
using Shortpad.Input.SharpHook;
using Shortpad.Platform.Input;
using Xunit;

namespace Shortpad.Platform.Tests;

public sealed class SharpHookCapabilitiesTests
{
    [Fact]
    public void MissingFeaturesDoNotClaimSuppressionOrCoordinates()
    {
        Assert.Equal(default(InputCapabilities), SharpHookCapabilities.FromFeatures(UioHookFeature.None));
        Assert.Equal(default(InputCapabilities), SharpHookCapabilities.FromFeatures(UioHookFeature.KeyTypedEvents));
    }

    [Fact]
    public void MapsFeaturesIndependently()
    {
        Assert.Equal(new InputCapabilities(true, false, false),
            SharpHookCapabilities.FromFeatures(UioHookFeature.EventSuppression));
        Assert.Equal(new InputCapabilities(false, true, true), SharpHookCapabilities.FromFeatures(
            UioHookFeature.AbsoluteMouseMovement | UioHookFeature.AbsoluteMouseButtonCoordinates));
    }
}
