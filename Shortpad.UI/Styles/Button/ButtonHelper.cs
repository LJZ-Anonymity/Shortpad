using System.Windows;

namespace Shortpad.UI.Styles.Button
{
    /// <summary>按钮模板使用的附加属性：圆角与下拉打开状态。</summary>
    public static class ButtonHelper
    {
        // 附加属性默认 5，模板通过 TemplateBinding 读取，可在 XAML 中单独覆盖。
        public static readonly DependencyProperty CornerRadiusProperty =
            DependencyProperty.RegisterAttached(
                "CornerRadius",
                typeof(CornerRadius),
                typeof(ButtonHelper),
                new FrameworkPropertyMetadata(new CornerRadius(5)));

        public static CornerRadius GetCornerRadius(DependencyObject obj)
            => (CornerRadius)obj.GetValue(CornerRadiusProperty);

        public static void SetCornerRadius(DependencyObject obj, CornerRadius value)
            => obj.SetValue(CornerRadiusProperty, value);

        // 由样式触发器监听，用于在弹出下拉时保持按钮的打开/按下外观。
        public static readonly DependencyProperty IsDropOpenProperty =
            DependencyProperty.RegisterAttached("IsDropOpen", typeof(bool), typeof(ButtonHelper),
                new FrameworkPropertyMetadata(false));

        public static bool GetIsDropOpen(DependencyObject d) => (bool)d.GetValue(IsDropOpenProperty);
        public static void SetIsDropOpen(DependencyObject d, bool value) => d.SetValue(IsDropOpenProperty, value);
    }
}