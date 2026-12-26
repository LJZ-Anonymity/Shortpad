using System.Windows;
using System.Windows.Controls;
using Shortpad.Database.Core;
using Shortpad.Services.Radial;

namespace Shortpad.Views.Settings;

public partial class RadialSettingsControl : UserControl
{
    private sealed record Choice(string Label, RadialSlotMode Mode, RadialActionRef? Action = null);
    private sealed record SceneChoice(string Label, string? Key);
    private static readonly string[] Directions = ["上", "右上", "右", "右下", "下", "左下", "左", "左上"];
    private RadialConfigurationSnapshot? snapshot;
    private RadialConfiguration? draft;
    private List<RadialActionRef> actions = [];
    private readonly ComboBox[] boxes = new ComboBox[8];
    private string? editingScene;
    private bool updating;

    public RadialSettingsControl()
    {
        InitializeComponent();
        KeyBox.ItemsSource = Enumerable.Range(13, 12).Select(n => "F" + n).ToArray();
        for (int i = 0; i < 8; i++)
        {
            SlotsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = Directions[i], VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 5, 12, 5) };
            Grid.SetRow(label, i);
            SlotsGrid.Children.Add(label);
            var box = new ComboBox { DisplayMemberPath = nameof(Choice.Label), HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(50, 3, 0, 3) };
            boxes[i] = box;
            Grid.SetRow(box, i);
            SlotsGrid.Children.Add(box);
            int index = i;
            box.SelectionChanged += (_, _) => SlotChanged(index);
        }
        Loaded += (_, _) => LoadDraft();
    }

    private void LoadDraft()
    {
        updating = true;
        try
        {
            snapshot = RadialConfigurationStore.ForCurrentUser().Load();
            var config = snapshot.Configuration;
            draft = config with
            {
                Global = config.Global.ToArray(),
                Scenes = config.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
            };
            using var db = new ButtonDatabase();
            actions = db.GetAllButtons().Where(x => x.Data.ActionType != null)
                .Select(x => new RadialActionRef(x.TableName, x.Data.ButtonID,
                    RadialLayoutResolver.Fingerprint(x.Data), x.Data.Title))
                .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            var scenes = new ActionPageDatabase().GetAllSceneData()
                .Where(s => s.SceneCount > 0 && !string.IsNullOrWhiteSpace(s.SceneTag) && !string.IsNullOrWhiteSpace(s.SceneProcess))
                .Select(s => s.SceneTag.Trim()).Concat(draft.Scenes.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
            SceneBox.ItemsSource = new[] { new SceneChoice("全局", null) }
                .Concat(scenes.Select(s => new SceneChoice(s, s))).ToArray();
            SceneBox.DisplayMemberPath = nameof(SceneChoice.Label);
            EnabledBox.IsChecked = config.Enabled;
            KeyBox.SelectedIndex = RadialInputHost.IsTrigger(config.TriggerKey) ? config.TriggerKey - 0x7C : -1;
            editingScene = null;
            SceneBox.SelectedIndex = 0;
            RenderSlots();
            SaveButton.IsEnabled = true;
            StatusText.Text = "";
        }
        catch (Exception ex)
        {
            draft = null;
            SaveButton.IsEnabled = false;
            StatusText.Text = "载入失败：" + ex.Message;
        }
        finally { updating = false; }
    }

    private void RenderSlots()
    {
        if (draft == null) return;
        var choices = new List<Choice>();
        if (editingScene != null) choices.Add(new("继承全局", RadialSlotMode.Inherit));
        choices.Add(new("禁用", RadialSlotMode.Disabled));
        choices.AddRange(actions.Select(a => new Choice(a.Title + " · " + a.Table + " #" + a.ButtonId, RadialSlotMode.Action, a)));
        for (int i = 0; i < 8; i++)
        {
            var slot = editingScene == null ? null : draft.Scenes[editingScene][i];
            var action = editingScene == null ? draft.Global[i] : slot?.Action;
            var mode = editingScene == null ? (action == null ? RadialSlotMode.Disabled : RadialSlotMode.Action) : slot!.Mode;
            boxes[i].ItemsSource = choices;
            var selected = choices.FirstOrDefault(c => c.Mode == mode && c.Action == action);
            if (selected == null && action != null)
            {
                // Keep an invalid reference visible until explicitly replaced.
                selected = new("已失效 · " + action.Title, RadialSlotMode.Action, action);
                boxes[i].ItemsSource = choices.Append(selected).ToArray();
            }
            boxes[i].SelectedItem = selected;
        }
    }

    private void SceneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || draft == null || SceneBox.SelectedItem is not SceneChoice scene) return;
        updating = true;
        try
        {
            editingScene = scene.Key;
            if (editingScene != null && !draft.Scenes.ContainsKey(editingScene))
                draft.Scenes[editingScene] = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), 8).ToArray();
            RenderSlots();
        }
        finally { updating = false; }
    }

    private void SlotChanged(int index)
    {
        if (updating || draft == null || boxes[index].SelectedItem is not Choice choice) return;
        if (editingScene == null) draft.Global[index] = choice.Action;
        else draft.Scenes[editingScene][index] = new(choice.Mode, choice.Action);
    }

    private void ReloadClick(object sender, RoutedEventArgs e) => LoadDraft();

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (draft == null || snapshot == null) return;
        bool enabled = EnabledBox.IsChecked == true;
        int trigger = KeyBox.SelectedIndex < 0 ? 0 : 0x7C + KeyBox.SelectedIndex;
        if (enabled && (!RadialInputHost.IsTrigger(trigger) ||
            !draft.Global.Any(a => a != null) && !draft.Scenes.Values.Any(s => s.Any(x => x.Mode == RadialSlotMode.Action))))
        {
            StatusText.Text = "请先选择触发键并绑定至少一个动作。";
            return;
        }
        try
        {
            var known = actions.ToHashSet();
            if (enabled && draft.Global.Concat(draft.Scenes.Values.SelectMany(s => s).Select(s => s.Action))
                .Any(a => a != null && !known.Contains(a)))
            {
                StatusText.Text = "存在已失效的动作，请重新绑定或禁用。";
                return;
            }
            var saved = RadialConfigurationStore.ForCurrentUser().Save(draft with { Enabled = enabled, TriggerKey = trigger }, snapshot.ETag);
            snapshot = saved;
            draft = saved.Configuration with
            {
                Global = saved.Configuration.Global.ToArray(),
                Scenes = saved.Configuration.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
            };
            if (Application.Current is App app) app.ReloadRadial();
            StatusText.Text = "轮盘设置已保存。";
        }
        catch (Exception ex) { StatusText.Text = "保存失败：" + ex.Message; }
    }
}
