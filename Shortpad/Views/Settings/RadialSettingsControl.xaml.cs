using Shortpad.Services.Radial;
using System.Windows.Controls;
using Shortpad.Database.Core;
using Shortpad.Views.Radial;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using Shortpad.UI.Media;
using Shortpad.Managers;
using System.Windows;
using System.Text.Json;
using Shortpad.Input;

namespace Shortpad.Views.Settings;

public partial class RadialSettingsControl : UserControl
{
    private sealed record TriggerChoice(int Value, string Label, bool Available, string? Hint);
    private sealed record SceneChoice(string Label, string? Key);
    private sealed class ActionChoice
    {
        public RadialActionRef Action { get; }
        public string Title => Action.Title;
        public string Table => Action.Table;
        public string Label => Title + " · " + Table + " #" + Action.ButtonId;
        public ImageSource Symbol { get; }
        private readonly Lazy<ImageSource?> bitmap;
        public ImageSource? Bitmap => bitmap.Value;

        internal ActionChoice(RadialActionRef action, string imagePath)
        {
            Action = action;
            bool legacy = LegacyIconMap.TryResolve(imagePath ?? "", out var icon);
            Symbol = legacy ? icon! : LucideIcons.File;
            bitmap = new(() =>
            {
                if (legacy || string.IsNullOrWhiteSpace(imagePath) || imagePath.StartsWith(new string((char)92, 2), StringComparison.Ordinal) ||
                    !System.IO.Path.IsPathFullyQualified(imagePath)) return null;
                try
                {
                    return System.IO.File.Exists(imagePath) ? ButtonManager.LoadIconSource(imagePath, 32) : null;
                }
                catch { return null; }
            });
        }
    }
    private int selectedSlot;
    private Dictionary<RadialActionRef, ActionChoice> actionChoices = new();
    private RadialConfigurationSnapshot? snapshot;
    private RadialConfiguration? draft;
    private List<RadialActionRef> actions = [];
    private RadialMenuSurface? surface;
    private string? editingScene;
    private bool updating;
    private bool loadedDraft;
    private bool appliedSinceOpen;
    private RadialConfiguration? original;
    internal event Action? DraftChanged;
    internal event Action<bool>? SectionSelected;
    private SceneChoice[] scenes = [];
    private Point? dragStart;
    private ActionChoice? dragAction;

    public RadialSettingsControl()
    {
        InitializeComponent();
        surface = new RadialMenuSurface(new(0, 0, new RadialActionRef?[RadialGeometry.SlotCount])) { EditMode = true };
        surface.UseTheme();
        PreviewHost.Child = surface;
        Loaded += (_, _) => { if (!loadedDraft) { LoadDraft(); original = snapshot?.Configuration; } };
    }

    private void SectionClick(object sender, RoutedEventArgs e)
    {
        if (Tabs != null && sender is RadioButton button)
            Tabs.SelectedIndex = button == ActionsSection ? 1 : 0;
    }

    private void SectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != Tabs || MenuSection == null || ActionsSection == null) return;
        MenuSection.IsChecked = Tabs.SelectedIndex == 0;
        ActionsSection.IsChecked = Tabs.SelectedIndex == 1;
        if (Tabs.SelectedIndex >= 0) SectionSelected?.Invoke(Tabs.SelectedIndex == 1);
    }

    internal void SelectSection(bool actions) => Tabs.SelectedIndex = actions ? 1 : 0;

    private static IEnumerable<TriggerChoice> TriggerChoices(int saved)
    {
        var panel = AppStateManager.OpenMainWindowConditions;
        yield return new(0, "-无-", true, null);
        foreach (var (value, label) in new[] { (RadialTriggers.Middle, "中键"), (RadialTriggers.Right, "右键"),
            (RadialTriggers.X1, "X1键"), (RadialTriggers.X2, "X2键") })
        {
            bool conflict = RadialTriggers.Conflicts(value, panel);
            yield return new(value, label, !conflict, conflict ? "已被面板触发占用" : null);
        }
        // Preserve an existing function-key binding until the user changes it.
        if (RadialTriggers.IsFunction(saved)) yield return new(saved, "F" + (saved - 0x70 + 1), true, null);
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
            var cards = db.GetAllButtons().Where(x => x.Data.ActionType != null)
                .Select(x => new ActionChoice(new(x.TableName, x.Data.ButtonID,
                    RadialLayoutResolver.Fingerprint(x.Data), x.Data.Title), x.Data.ImagePath))
                .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
            actions = cards.Select(x => x.Action).ToList();
            actionChoices = cards.GroupBy(x => x.Action).ToDictionary(g => g.Key, g => g.First());
            var sceneNames = new ActionPageDatabase().GetAllSceneData()
                .Where(s => s.SceneCount > 0 && !string.IsNullOrWhiteSpace(s.SceneTag) && !string.IsNullOrWhiteSpace(s.SceneProcess))
                .Select(s => s.SceneTag.Trim()).Concat(draft.Scenes.Keys)
                .Where(s => !string.Equals(s, "_global", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
            scenes = new[] { new SceneChoice("全局", null) }
                .Concat(sceneNames.Select(s => new SceneChoice(s, s))).ToArray();
            SceneFilter.Text = "";
            SceneList.ItemsSource = scenes;
            SceneList.SelectedIndex = 0;
            var triggers = TriggerChoices(config.TriggerKey).ToArray();
            TriggerBox.ItemsSource = triggers;
            TriggerBox.SelectedItem = triggers.FirstOrDefault(t => t.Value == config.TriggerKey) ?? triggers[0];
            EnabledBox.IsChecked = config.Enabled;
            editingScene = null;
            DiameterSlider.Value = config.Diameter;
            FontSlider.Value = config.FontSize;
            TimeoutSlider.Value = Math.Clamp(config.Options.MaxAgeMs, 1000, 60000);
            ActionList.ItemsSource = cards;
            FilterActions();
            RenderPreview();
            loadedDraft = true;
            StatusText.Text = "";
        }
        catch (Exception ex)
        {
            draft = null;
            loadedDraft = true;
            StatusText.Text = "载入失败：" + ex.Message;
        }
        finally { updating = false; }
    }

    private void RenderPreview()
    {
        if (draft == null || surface == null) return;
        RadialSlot[]? scene = editingScene == null ? null : draft.Scenes[editingScene];
        var known = actions.ToHashSet();
        var layout = RadialLayoutResolver.Resolve(draft.Revision, 0, draft.Global, scene, known.Contains);
        surface.SetLayout(layout);
        surface.IconResolver = action => actionChoices.TryGetValue(action, out var choice) ? choice.Bitmap ?? choice.Symbol : null;
        UpdateAppearance();
        HighlightDirection();
        InheritButton.IsEnabled = editingScene != null;
    }

    private void HighlightDirection()
    {
        if (surface == null) return;
        surface.Highlight = (RadialDirection)(selectedSlot % RadialGeometry.Directions);
        surface.HighlightRing = selectedSlot / RadialGeometry.Directions;
        surface.InvalidateVisual();
    }

    private void SceneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || draft == null || SceneList.SelectedItem is not SceneChoice scene) return;
        editingScene = scene.Key;
        if (editingScene != null && !draft.Scenes.ContainsKey(editingScene))
            draft.Scenes[editingScene] = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
        FilterActions();
        RenderPreview();
    }

    private void SceneFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (SceneList == null || scenes.Length == 0) return;
        string query = SceneFilter.Text.Trim();
        bool wasUpdating = updating;
        updating = true;
        try
        {
            SceneList.ItemsSource = scenes.Where(s => query.Length == 0 ||
                s.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            SceneList.SelectedItem = SceneList.Items.Cast<SceneChoice>().FirstOrDefault(s =>
                string.Equals(s.Key, editingScene, StringComparison.OrdinalIgnoreCase));
        }
        finally { updating = wasUpdating; }
        if (!updating && SceneList.SelectedItem is SceneChoice selected && selected.Key != editingScene)
        {
            editingScene = selected.Key;
            RenderPreview();
        }
    }

    private void AppearanceChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateAppearance();
        NotifyDraftChanged();
    }

    private void DraftInputChanged(object sender, RoutedEventArgs e) => NotifyDraftChanged();

    private void NotifyDraftChanged()
    {
        if (!updating && loadedDraft) DraftChanged?.Invoke();
    }

    private void UpdateAppearance()
    {
        if (surface == null || DiameterSlider == null || FontSlider == null) return;
        surface.SetAppearance(DiameterSlider.Value, FontSlider.Value);
    }

    private void PreviewKeyDown(object sender, KeyEventArgs e)
    {
        int ring = selectedSlot / RadialGeometry.Directions;
        int direction = selectedSlot % RadialGeometry.Directions;
        switch (e.Key)
        {
            case Key.Left: direction = (direction + 7) % 8; break;
            case Key.Right: direction = (direction + 1) % 8; break;
            case Key.Up: direction = 0; break;
            case Key.Down: direction = 4; break;
            case Key.PageUp: ring = Math.Max(0, ring - 1); break;
            case Key.PageDown: ring = Math.Min(RadialGeometry.RingCount - 1, ring + 1); break;
            default: return;
        }
        selectedSlot = ring * RadialGeometry.Directions + direction;
        HighlightDirection();
        e.Handled = true;
    }

    private void SetSlot(int index, RadialSlotMode mode, RadialActionRef? action = null)
    {
        if (draft == null || index is < 0 or >= RadialGeometry.SlotCount) return;
        if (mode == RadialSlotMode.Action && (action == null || !actions.Contains(action))) return;
        if (editingScene == null) draft.Global[index] = mode == RadialSlotMode.Action ? action : null;
        else draft.Scenes[editingScene][index] = new(mode, action);
        selectedSlot = index;
        RenderPreview();
        NotifyDraftChanged();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e) => FilterActions();

    private void FilterActions()
    {
        if (ActionList?.ItemsSource == null) return;
        var view = CollectionViewSource.GetDefaultView(ActionList.ItemsSource);
        string query = FilterBox.Text.Trim();
        view.Filter = item => item is ActionChoice a && (query.Length == 0 ||
            a.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void ActionMouseDown(object sender, MouseButtonEventArgs e)
    {
        dragStart = e.GetPosition(this);
        var item = ItemsControl.ContainerFromElement(ActionList, e.OriginalSource as DependencyObject) as ListBoxItem;
        dragAction = item?.DataContext as ActionChoice;
    }

    private void ActionMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || dragStart is not { } start || dragAction == null) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var action = dragAction.Action;
        dragStart = null;
        dragAction = null;
        try { DragDrop.DoDragDrop(ActionList, new DataObject(typeof(RadialActionRef), action), DragDropEffects.Copy); }
        finally { HighlightDirection(); }
    }

    private int Hit(Point p)
    {
        double size = surface is { ActualWidth: > 0, ActualHeight: > 0 } ?
            Math.Min(surface.ActualWidth, surface.ActualHeight) : RadialGeometry.ReferenceDiameter;
        double center = size / 2;
        return RadialGeometry.HitSlot(new(center, center), new(p.X, p.Y), size);
    }

    private bool TryDrag(DragEventArgs e, out RadialActionRef? action, out int direction)
    {
        action = e.Data.GetDataPresent(typeof(RadialActionRef)) ? e.Data.GetData(typeof(RadialActionRef)) as RadialActionRef : null;
        direction = surface == null ? -1 : Hit(e.GetPosition(surface));
        return draft != null && action != null && actions.Contains(action) && direction >= 0;
    }

    private void PreviewDragOver(object sender, DragEventArgs e)
    {
        bool valid = TryDrag(e, out _, out int direction);
        e.Effects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        if (surface != null)
        {
            surface.Highlight = valid ? (RadialDirection)(direction % RadialGeometry.Directions) : null;
            surface.HighlightRing = valid ? direction / RadialGeometry.Directions : 0;
            surface.InvalidateVisual();
        }
        e.Handled = true;
    }

    private void PreviewDragLeave(object sender, DragEventArgs e) => HighlightDirection();

    private void PreviewDrop(object sender, DragEventArgs e)
    {
        if (TryDrag(e, out var action, out int direction)) SetSlot(direction, RadialSlotMode.Action, action);
        HighlightDirection();
        e.Handled = true;
    }

    private void PreviewClick(object sender, MouseButtonEventArgs e)
    {
        if (surface == null) return;
        int direction = Hit(e.GetPosition(surface));
        if (direction >= 0)
        {
            selectedSlot = direction;
            ((Border)sender).Focus();
            HighlightDirection();
        }
    }

    private void AssignClick(object sender, RoutedEventArgs e)
    {
        if (ActionList.SelectedItem is ActionChoice a) SetSlot(selectedSlot, RadialSlotMode.Action, a.Action);
    }
    private void ClearClick(object sender, RoutedEventArgs e) => SetSlot(selectedSlot, RadialSlotMode.Disabled);
    private void InheritClick(object sender, RoutedEventArgs e)
    {
        if (editingScene != null) SetSlot(selectedSlot, RadialSlotMode.Inherit);
    }
    private void ReloadClick(object sender, RoutedEventArgs e)
    {
        string? previousTag = snapshot?.ETag;
        LoadDraft();
        if (snapshot != null && snapshot.ETag != previousTag)
        {
            original = snapshot.Configuration;
            appliedSinceOpen = false;
        }
        NotifyDraftChanged();
    }

    private RadialConfiguration? CaptureDraft() => draft == null ? null : draft with
    {
        Enabled = EnabledBox.IsChecked == true,
        TriggerKey = (TriggerBox.SelectedItem as TriggerChoice)?.Value ?? 0,
        Diameter = DiameterSlider.Value, FontSize = FontSlider.Value,
        Options = draft.Options with { MaxAgeMs = (long)TimeoutSlider.Value }
    };

    private static bool SameConfiguration(RadialConfiguration a, RadialConfiguration b) =>
        JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    internal bool HasPendingChanges => CaptureDraft() is { } value && snapshot != null &&
        !SameConfiguration(value, snapshot.Configuration);

    internal bool CanUndo => HasPendingChanges || appliedSinceOpen;

    internal bool ApplyDraft(out string? error)
    {
        error = null;
        if (draft == null || snapshot == null) { error = "轮盘配置未载入。"; return false; }
        if (!HasPendingChanges) return true;
        bool enabled = EnabledBox.IsChecked == true;
        int trigger = (TriggerBox.SelectedItem as TriggerChoice)?.Value ?? 0;
        if (enabled && (!RadialTriggers.IsSupported(trigger) ||
            RadialTriggers.Conflicts(trigger, AppStateManager.OpenMainWindowConditions)))
        {
            StatusText.Text = error = "请选择未被面板占用的触发按键。";
            return false;
        }
        if (enabled && !draft.Global.Any(a => a != null) && !draft.Scenes.Values.Any(s => s.Any(x => x.Mode == RadialSlotMode.Action)))
        {
            StatusText.Text = error = "请先绑定至少一个动作。";
            return false;
        }
        try
        {
            var known = actions.ToHashSet();
            if (enabled && draft.Global.Concat(draft.Scenes.Values.SelectMany(s => s).Select(s => s.Action))
                .Any(a => a != null && !known.Contains(a)))
            {
                StatusText.Text = error = "存在已失效的动作，请重新绑定或清空。";
                return false;
            }
            var saved = RadialConfigurationStore.ForCurrentUser().Save(draft with
            {
                Enabled = enabled, TriggerKey = trigger,
                Diameter = DiameterSlider.Value, FontSize = FontSlider.Value,
                Options = draft.Options with { MaxAgeMs = (long)TimeoutSlider.Value }
            }, snapshot.ETag);
            snapshot = saved;
            appliedSinceOpen = true;
            draft = saved.Configuration with
            {
                Global = saved.Configuration.Global.ToArray(),
                Scenes = saved.Configuration.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
            };
            if (Application.Current is App app) app.ReloadRadial();
            StatusText.Text = "轮盘设置已保存。";
            return true;
        }
        catch (Exception ex) { StatusText.Text = error = "保存失败：" + ex.Message; return false; }
    }

    internal bool UndoDraft(out string? error)
    {
        error = null;
        try
        {
            if (appliedSinceOpen && original != null && snapshot != null)
            {
                RadialConfigurationStore.ForCurrentUser().Save(original, snapshot.ETag);
                if (Application.Current is App app) app.ReloadRadial();
                appliedSinceOpen = false;
            }
            LoadDraft();
            if (draft != null) return true;
            error = StatusText.Text;
            return false;
        }
        catch (Exception ex) { StatusText.Text = error = "撤销失败：" + ex.Message; return false; }
    }
}
