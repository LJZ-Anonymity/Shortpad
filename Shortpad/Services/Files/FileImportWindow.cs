using System.Windows.Controls.Primitives;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shortpad.Database.Core;
using Shortpad.Managers;

namespace Shortpad.Services.Files;

/// <summary>把外部文件添加为 Shortpad 动作时，选择目标场景和空槽位的对话框。</summary>
internal sealed class FileImportWindow : Window
{
    private sealed record Page(string Table, int Index, string Label);
    private readonly ListBox pages = new() { MinWidth = 165, DisplayMemberPath = "Label" };
    private readonly UniformGrid slots = new() { Columns = 4 };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button save = new() { Content = "添加到选中槽位", IsEnabled = false, Padding = new Thickness(12, 6, 12, 6) };
    private readonly string path;
    private int? selected;

    public FileImportWindow(string path)
    {
        this.path = path;
        Title = "添加到 Shortpad";
        Width = 570; Height = 390; MinWidth = 470; MinHeight = 330;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "WindowBackgroundBrush");
        var root = new StackPanel { Margin = new Thickness(18) };
        var preview = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        try
        {
            if (IconManager.GetIcon(path) is ImageSource icon)
                preview.Children.Add(new Image { Source = icon, Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0) });
        }
        catch { }
        preview.Children.Add(new TextBlock { Text = Path.GetFileName(path) + "\n" + path, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(preview);
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(pages);
        var slotBox = new Border { Margin = new Thickness(12, 0, 0, 0), Child = slots };
        Grid.SetColumn(slotBox, 1);
        body.Children.Add(slotBox);
        root.Children.Add(body);
        root.Children.Add(message);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(save);
        var cancel = new Button { Content = "取消", IsCancel = true, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        try
        {
            var db = new ActionPageDatabase();
            // 只列出有内容且最多前 10 页的场景，和主界面允许编辑的面板范围保持一致。
            pages.ItemsSource = db.GetAllSceneData().Where(s => s.SceneCount > 0)
                .SelectMany(s => Enumerable.Range(0, Math.Min(s.SceneCount, 10))
                    .Select(i => new Page(s.SceneName, i, s.SceneName + " · " + (i + 1)))).ToArray();
            pages.SelectionChanged += (_, _) => LoadSlots();
            pages.SelectedIndex = pages.Items.Count > 0 ? 0 : -1;
            if (pages.Items.Count == 0) message.Text = "没有可用面板。";
        }
        catch (Exception) { message.Text = "无法读取面板，请检查数据库。"; }
        save.Click += (_, _) => Save();
    }

    private void LoadSlots()
    {
        selected = null; save.IsEnabled = false; slots.Children.Clear();
        if (pages.SelectedItem is not Page page) return;
        try
        {
            var db = new ButtonDatabase();
            var occupied = db.GetButtonDataByTableName(page.Table).Select(b => b.ButtonID).ToHashSet();
            int rows = page.Table == "_global" ? 3 : 4;
            for (int row = 1; row <= rows; row++)
                for (int col = 1; col <= 4; col++)
                {
                    // 槽位 ID 编码为 页序号*100 + 行号*10 + 列号，与主界面布局约定一致。
                    int id = page.Index * 100 + row * 10 + col;
                    bool filled = occupied.Contains(id);
                    var button = new Button { Content = filled ? "已占用" : $"{row},{col}", IsEnabled = !filled,
                        Margin = new Thickness(2), Padding = new Thickness(4, 6, 4, 6), Tag = id };
                    button.Click += (_, _) =>
                    {
                        selected = id; save.IsEnabled = true;
                        foreach (Button item in slots.Children) item.FontWeight = ReferenceEquals(item, button) ? FontWeights.Bold : FontWeights.Normal;
                        message.Text = "已选择空槽，确认后添加。";
                    };
                    slots.Children.Add(button);
                }
            message.Text = occupied.Any(id => id / 100 == page.Index) && slots.Children.OfType<Button>().All(b => !b.IsEnabled)
                ? "此页已满，请选择其他面板。" : "请选择一个空槽位。";
        }
        catch (Exception) { message.Text = "无法读取槽位。"; }
    }

    private void Save()
    {
        if (selected is not int id || pages.SelectedItem is not Page page) return;
        try
        {
            string result = FileActionFactory.Save(path, page.Table, id);
            message.Text = result;
            if (result == "已添加文件动作。") { DialogResult = true; return; }
            // 保存失败时重新读取占用情况，避免用户基于过期的空槽位再次确认。
            LoadSlots();
            message.Text = result;
        }
        catch (Exception) { message.Text = "添加失败，目标可能已变更。请重新选择。"; LoadSlots(); }
    }
}
