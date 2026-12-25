using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Shortpad.Windows.Menus;
using Shortpad.UI.Media;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class OperationSubmenuTests
{
    [Fact]
    public void AnchoredPopupsOpenRecursivelyAndClose()
    {
        WpfTestHost.Run(() =>
        {
            var parent = new Button { Content = "信息", Width = 150, Height = 25 };
            var window = new Window { Content = parent, Width = 200, Height = 80, Opacity = 0,
                ShowActivated = false, ShowInTaskbar = false, Left = 100, Top = 100 };
            using var controller = new OperationSubmenuController(transparentForTest: true);
            controller.Register(parent, [new("复制", LucideIcons.Files, null,
                [new("名称", LucideIcons.File, (_, _) => { })])]);
            window.Show();
            try
            {
                controller.Open(parent, false);
                var levels = (IList)typeof(OperationSubmenuController).GetField("_levels",
                    BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
                Assert.Single(levels);
                var popup = (Popup)levels[0]!.GetType().GetField("Item2")!.GetValue(levels[0])!;
                Assert.Same(parent, popup.PlacementTarget);
                var surface = (Grid)popup.Child;
                var stack = (StackPanel)((Border)surface.Children[1]).Child;
                var child = (Button)stack.Children[0];
                surface.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
                var parentCenter = parent.PointToScreen(new Point(0, parent.ActualHeight / 2));
                var childCenter = child.PointToScreen(new Point(0, child.ActualHeight / 2));
                Assert.True(Math.Abs(parentCenter.Y - childCenter.Y) <= 3,
                    $"parent={parentCenter}, child={childCenter}, firstHeight={child.ActualHeight}, top={child.TranslatePoint(new Point(), surface)}");
                controller.Open(child, false);
                Assert.Equal(2, levels.Count);
                controller.CloseAll();
                Assert.Empty(levels);
            }
            finally { window.Close(); }
        });
    }
}
