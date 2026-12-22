namespace Shortpad.Helpers.UI
{
    /// <summary>
    /// 记录鼠标是否悬停在设置窗口的按键测试按钮上。
    /// UI 线程通过鼠标事件写入，全局钩子线程读取。
    /// </summary>
    internal static class TestButtonHoverState
    {
        private static volatile bool _isHovered;

        public static bool IsHovered
        {
            get => _isHovered;
            set => _isHovered = value;
        }
    }
}
