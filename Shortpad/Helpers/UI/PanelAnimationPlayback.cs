using System.Windows.Controls;
using WpfAnimatedGif;

namespace Shortpad.Helpers.UI;

// Keep each panel image's playback state even if its GIF controller is created later.
internal static class PanelAnimationPlayback
{
    internal static void SetPlaying(Image image, bool playing)
    {
        ImageBehavior.SetAutoStart(image, playing);
        var controller = ImageBehavior.GetAnimationController(image);
        if (playing) controller?.Play();
        else controller?.Pause();
    }
}
