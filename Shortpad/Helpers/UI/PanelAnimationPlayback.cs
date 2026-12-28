using System.Windows.Controls;
using WpfAnimatedGif;

namespace Shortpad.Helpers.UI;

// 即使 GIF 控制器稍后才创建，也保留每个面板图像的播放状态。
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
