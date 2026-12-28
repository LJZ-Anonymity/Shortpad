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
using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;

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
    private RadialLayout? previewLayout;
    private Dictionary<RadialActionRef, ActionChoice> actionChoices = new();
    private RadialConfigurationSnapshot? snapshot;
    private RadialConfiguration? draft;
    private List<RadialActionRef> actions = [];
    private RadialActionCatalog catalog = new([]);
    private RadialMenuSurface? surface;
    private string? editingScene;
    private bool updating;
    private bool inlineScene;
    private bool loadedDraft;
    private bool appliedSinceOpen;
    private RadialConfiguration? original;
    private OpenMainWindow? panelDraft;
    internal int? ReservedTrigger => loadedDraft
        ? EnabledBox.IsChecked == true ? (TriggerBox.SelectedItem as TriggerChoice)?.Value ?? 0 : 0
        : null;

    internal void RefreshTriggerAvailability(OpenMainWindow? panel)
    {
        panelDraft = panel;
        if (!loadedDraft) return;
        int selected = (TriggerBox.SelectedItem as TriggerChoice)?.Value ?? 0;
        bool wasUpdating = updating;
        updating = true;
        try
        {
            var choices = TriggerChoices(selected, panel).ToArray();
            TriggerBox.ItemsSource = choices;
            TriggerBox.SelectedItem = choices.FirstOrDefault(t => t.Value == selected) ?? choices[0];
        }
        finally { updating = wasUpdating; }
    }
    internal event Action? DraftChanged;
    internal event Action<bool>? SectionSelected;
    private SceneChoice[] scenes = [];
    private Point? dragStart;
    private ActionChoice? dragAction;
    private Point? slotDragStart;
    private int slotDragIndex = -1;
    private sealed record SlotDrag(RadialSettingsControl Owner, int Index);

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

    internal void EditScene(string sceneKey)
    {
        if (!loadedDraft) LoadDraft();
        else if (inlineScene)
        {
            try { SetInlineSnapshot(RadialConfigurationStore.ForCurrentUser().Load()); }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "载入轮盘失败：" + ex.Message, "场景动作轮盘",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        SectionHeader.Visibility = Visibility.Collapsed;
        Tabs.Padding = new Thickness(0);
        EditorFooter.Visibility = Visibility.Collapsed;
        SceneAndActionsPanel.Visibility = Visibility.Collapsed;
        ActionPickerColumn.Width = new GridLength(0);
        PreviewViewbox.HorizontalAlignment = HorizontalAlignment.Center;
        AssignButton.Visibility = Visibility.Collapsed;
        SceneActionsGroup.Header = "场景动作轮盘";
        SceneActionsHint.Text = "拖入上方动作，或拖动槽位交换位置。更改会自动保存。";
        inlineScene = true;
        PreviewViewbox.MaxWidth = PreviewViewbox.MaxHeight = 720;
        SelectSection(true);
        string? key = string.Equals(sceneKey, "_global", StringComparison.OrdinalIgnoreCase) ? null : sceneKey;
        var choice = scenes.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        if (choice == null)
        {
            choice = new SceneChoice(key ?? "全局", key);
            scenes = [.. scenes, choice];
            SceneList.ItemsSource = scenes;
        }
        SceneList.SelectedItem = choice;
        FilterActions();
    }

    private static IEnumerable<TriggerChoice> TriggerChoices(int saved, OpenMainWindow? panel)
    {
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
            var store = RadialConfigurationStore.ForCurrentUser();
            snapshot = store.Load();
            var config = snapshot.Configuration;
            var cards = ReadActionChoices();
            config = catalog.Resolve(config);
            var known = actions.ToHashSet();
            var cleaned = RadialLayoutResolver.RemoveInvalid(config, known.Contains);
            config = cleaned; // Opening the editor must not write configuration.
            draft = config with
            {
                Global = config.Global.ToArray(),
                Scenes = config.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
            };
            var sceneNames = new ActionPageDatabase().GetAllSceneData()
                .Where(s => !string.IsNullOrWhiteSpace(s.SceneTag))
                .Select(s => s.SceneTag.Trim()).Concat(draft.Scenes.Keys)
                .Where(s => !string.Equals(s, "_global", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
            scenes = new[] { new SceneChoice("全局", null), new SceneChoice("通用", "common") }
                .Concat(sceneNames.Where(s => !string.Equals(s, "common", StringComparison.OrdinalIgnoreCase))
                    .Select(s => new SceneChoice(s switch { "desktop" => "桌面", "taskbar" => "任务栏", _ => s }, s))).ToArray();
            SceneList.ItemsSource = scenes;
            SceneList.SelectedIndex = 0;
            var triggers = TriggerChoices(config.TriggerKey, panelDraft ?? AppStateManager.OpenMainWindowConditions).ToArray();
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

    private ActionChoice[] ReadActionChoices()
    {
        var entries = new ButtonDatabase().GetAllButtons();
        catalog = new(entries);
        var cards = entries.Where(x => x.Data.ActionType != null)
            .Select(x => (Action: RadialActionCatalog.Create(x.TableName, x.Data), x.Data.ImagePath))
            .Where(x => catalog.Resolve(x.Action) != null)
            .Select(x => new ActionChoice(x.Action, x.ImagePath))
            .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
        actions = cards.Select(x => x.Action).ToList();
        actionChoices = cards.GroupBy(x => x.Action).ToDictionary(g => g.Key, g => g.First());
        return cards;
    }

    internal void RefreshActionChoices()
    {
        if (draft == null) return;
        ActionList.ItemsSource = ReadActionChoices();
        FilterActions();
        RenderPreview();
    }

    private void RenderPreview()
    {
        if (draft == null || surface == null) return;
        RadialSlot[]? scene = editingScene == null ? null : draft.Scenes.GetValueOrDefault(editingScene);
        var known = actions.ToHashSet();
        var common = editingScene == null || string.Equals(editingScene, "common", StringComparison.OrdinalIgnoreCase)
            ? null : draft.Scenes.GetValueOrDefault("common");
        var layout = RadialLayoutResolver.Resolve(draft.Revision, 0, draft.Global, scene, known.Contains, common);
        previewLayout = layout;
        surface.SetLayout(layout);
        surface.IconResolver = action => actionChoices.TryGetValue(action, out var choice) ? choice.Bitmap ?? choice.Symbol : null;
        UpdateAppearance();
        HighlightDirection();
        InlineInheritButton.IsEnabled = editingScene != null;
        InlineInheritButton.Content = string.Equals(editingScene, "common", StringComparison.OrdinalIgnoreCase)
            ? "继承全局" : "继承通用";
    }

    private void HighlightDirection()
    {
        if (surface == null) return;
        surface.Highlight = (RadialDirection)(selectedSlot % RadialGeometry.Directions);
        surface.HighlightRing = selectedSlot / RadialGeometry.Directions;
        surface.InvalidateVisual();
        UpdateInlineSlotInfo();
    }

    private double inlineAvailableWidth, inlineAvailableHeight;

    internal void SetInlinePreviewSize(double availableWidth, double availableHeight)
    {
        if (!inlineScene || !double.IsFinite(availableWidth) || !double.IsFinite(availableHeight) ||
            availableWidth <= 0 || availableHeight <= 0) return;
        inlineAvailableWidth = availableWidth;
        inlineAvailableHeight = availableHeight;
        UpdateInlinePreviewSize();
    }

    private void SceneActionsGroup_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (inlineScene) UpdateInlinePreviewSize();
    }

    private void UpdateInlinePreviewSize()
    {
        if (inlineAvailableWidth <= 0 || inlineAvailableHeight <= 0) return;
        // The header, wrapped hint, slot controls and card margins vary with DPI
        // and available width. Measure their actual space instead of a fixed offset.
        double chrome = SceneActionsGroup.ActualHeight - PreviewViewbox.ActualHeight
            + SceneActionsGroup.Margin.Top + SceneActionsGroup.Margin.Bottom;
        if (SceneActionsGroup.ActualHeight <= 0 || PreviewViewbox.ActualHeight <= 0)
            chrome = 120;
        double size = Math.Max(1, Math.Min(inlineAvailableWidth - 42, inlineAvailableHeight - chrome - 3));
        if (Math.Abs(PreviewViewbox.MaxWidth - size) > 0.5)
            PreviewViewbox.MaxWidth = PreviewViewbox.MaxHeight = size;
    }

    private void UpdateInlineSlotInfo()
    {
        if (draft == null || previewLayout == null) return;
        var action = previewLayout.Slots[selectedSlot];
        InlineSlotName.Text = action?.Title ?? "未绑定";
        InlineSlotIcon.Source = action != null && actionChoices.TryGetValue(action, out var choice)
            ? choice.Bitmap ?? choice.Symbol : null;
        InlineSlotIcon.Visibility = InlineSlotIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        string source = "全局";
        if (editingScene != null)
        {
            var sceneSlot = draft.Scenes.GetValueOrDefault(editingScene)?[selectedSlot];
            if (sceneSlot is { Mode: not RadialSlotMode.Inherit })
                source = string.Equals(editingScene, "common", StringComparison.OrdinalIgnoreCase) ? "通用" : "当前场景";
            else if (!string.Equals(editingScene, "common", StringComparison.OrdinalIgnoreCase) &&
                     draft.Scenes.GetValueOrDefault("common")?[selectedSlot] is { Mode: not RadialSlotMode.Inherit })
                source = "通用";
        }
        InlineSlotSource.Text = "来源：" + source;
    }

    private void SceneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || draft == null || SceneList.SelectedItem is not SceneChoice scene) return;
        editingScene = scene.Key;
        FilterActions();
        RenderPreview();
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
        if (inlineScene)
        {
            SaveInlineSlots([(index, mode, action)]);
            return;
        }
        if (editingScene == null) draft.Global[index] = mode == RadialSlotMode.Action ? action : null;
        else
        {
            if (!draft.Scenes.TryGetValue(editingScene, out var slots))
                draft.Scenes[editingScene] = slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
            slots[index] = new(mode, action);
        }
        selectedSlot = index;
        RenderPreview();
        NotifyDraftChanged();
    }

    private void SaveInlineSlots((int Index, RadialSlotMode Mode, RadialActionRef? Action)[] changes, bool revealGlobal = false)
    {
        if (snapshot == null || draft == null) return;
        var store = RadialConfigurationStore.ForCurrentUser();
        try
        {
            var latest = store.Load();
            if (latest.ETag != snapshot.ETag)
                throw new InvalidOperationException("轮盘配置已在其他窗口更改，请重新操作。");
            var resolved = catalog.Resolve(latest.Configuration);
            var config = resolved with
            {
                Global = resolved.Global.ToArray(),
                Scenes = resolved.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
            };
            foreach (var (index, mode, action) in changes)
            {
                if (editingScene == null) config.Global[index] = mode == RadialSlotMode.Action ? action : null;
                else
                {
                    if (!config.Scenes.TryGetValue(editingScene, out var slots))
                        config.Scenes[editingScene] = slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
                    slots[index] = new(mode, action);
                }
            }
            if (revealGlobal && editingScene == null)
                RevealGlobalSlots(config, changes.Where(c => c.Mode == RadialSlotMode.Action).Select(c => c.Index));
            var saved = store.Save(config, latest.ETag);
            SetInlineSnapshot(saved);
            if (Application.Current is App app) app.ReloadRadial();
        }
        catch (Exception ex)
        {
            try { SetInlineSnapshot(store.Load()); } catch { RenderPreview(); }
            MessageBox.Show(Window.GetWindow(this), "轮盘保存失败：" + ex.Message, "场景动作轮盘",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SetInlineSnapshot(RadialConfigurationSnapshot value)
    {
        snapshot = value;
        var resolved = catalog.Resolve(value.Configuration);
        draft = resolved with
        {
            Global = resolved.Global.ToArray(),
            Scenes = resolved.Scenes.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.OrdinalIgnoreCase)
        };
        RenderPreview();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e) => FilterActions();

    private void FilterActions()
    {
        if (ActionList?.ItemsSource == null) return;
        var view = CollectionViewSource.GetDefaultView(ActionList.ItemsSource);
        string query = FilterBox.Text.Trim();
        string sceneTable = editingScene ?? "_global";
        view.Filter = item => item is ActionChoice a && (!inlineScene || string.Equals(a.Table, sceneTable, StringComparison.OrdinalIgnoreCase)) && (query.Length == 0 ||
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
        if (action == null && inlineScene && e.Data.GetDataPresent(typeof(ButtonData)) &&
            e.Data.GetData(typeof(ButtonData)) is ButtonData data && data.ActionType != null)
        {
            action = actions.FirstOrDefault(a => !string.IsNullOrEmpty(data.ActionUid) && a.ActionUid == data.ActionUid);
        }
        direction = surface == null ? -1 : Hit(e.GetPosition(surface));
        return draft != null && action != null && actions.Contains(action) && direction >= 0;
    }

    private bool TrySlotDrag(DragEventArgs e, out int from, out int to)
    {
        from = to = -1;
        if (surface == null || previewLayout == null ||
            !e.Data.GetDataPresent(typeof(SlotDrag)) || e.Data.GetData(typeof(SlotDrag)) is not SlotDrag drag ||
            drag.Owner != this || drag.Index < 0 || drag.Index >= previewLayout.Slots.Count ||
            previewLayout.Slots[drag.Index] == null) return false;
        from = drag.Index;
        to = Hit(e.GetPosition(surface));
        return to >= 0 && to != from;
    }

    private void PreviewDragOver(object sender, DragEventArgs e)
    {
        bool swap = TrySlotDrag(e, out _, out int direction);
        bool valid = swap || TryDrag(e, out _, out direction);
        e.Effects = swap ? DragDropEffects.Move : valid ? DragDropEffects.Copy : DragDropEffects.None;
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
        if (TrySlotDrag(e, out int from, out int to)) SwapSlots(from, to);
        else if (TryDrag(e, out var action, out int direction)) SetSlot(direction, RadialSlotMode.Action, action);
        HighlightDirection();
        e.Handled = true;
    }

    private void SwapSlots(int from, int to)
    {
        if (draft == null || previewLayout == null || from == to ||
            from < 0 || to < 0 || from >= previewLayout.Slots.Count || to >= previewLayout.Slots.Count) return;
        var first = previewLayout.Slots[from];
        var second = previewLayout.Slots[to];
        if (first == null || !actions.Contains(first) || second != null && !actions.Contains(second)) return;
        var changes = new[]
        {
            (from, second == null ? RadialSlotMode.Disabled : RadialSlotMode.Action, second),
            (to, first == null ? RadialSlotMode.Disabled : RadialSlotMode.Action, first)
        };
        if (inlineScene) SaveInlineSlots(changes, revealGlobal: true);
        else
        {
            // Apply both ends to the same draft before publishing the new preview.
            // An inherited source must be explicitly disabled in this scene.
            if (editingScene == null)
            {
                draft.Global[from] = second;
                draft.Global[to] = first;
                RevealGlobalSlots(draft, changes.Where(c => c.Item2 == RadialSlotMode.Action).Select(c => c.Item1));
            }
            else
            {
                if (!draft.Scenes.TryGetValue(editingScene, out var slots))
                    draft.Scenes[editingScene] = slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
                slots[from] = new(second == null ? RadialSlotMode.Disabled : RadialSlotMode.Action, second);
                slots[to] = new(RadialSlotMode.Action, first);
            }
            selectedSlot = to;
            RenderPreview();
            NotifyDraftChanged();
        }
    }

    // A disabled common slot masks the global slot at runtime. When the user
    // explicitly moves a global action there, let that slot inherit again.
    // Keep explicit actions and all other scene overrides untouched.
    private static void RevealGlobalSlots(RadialConfiguration config, IEnumerable<int> indices)
    {
        if (!config.Scenes.TryGetValue("common", out var common)) return;
        foreach (int index in indices)
            if (common[index].Mode == RadialSlotMode.Disabled)
                common[index] = new(RadialSlotMode.Inherit);
    }

    private void PreviewClick(object sender, MouseButtonEventArgs e)
    {
        if (surface == null) return;
        int direction = Hit(e.GetPosition(surface));
        slotDragStart = null;
        slotDragIndex = -1;
        if (direction >= 0)
        {
            selectedSlot = direction;
            if (previewLayout?.Slots[direction] != null)
            {
                slotDragStart = e.GetPosition(this);
                slotDragIndex = direction;
            }
            ((Border)sender).Focus();
            HighlightDirection();
        }
    }

    private void PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        slotDragStart = null;
        slotDragIndex = -1;
    }

    private void PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            slotDragStart = null;
            slotDragIndex = -1;
            return;
        }
        if (slotDragStart is not { } start || slotDragIndex < 0) return;
        var point = e.GetPosition(this);
        if (Math.Abs(point.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(point.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var drag = new SlotDrag(this, slotDragIndex);
        slotDragStart = null;
        slotDragIndex = -1;
        try { DragDrop.DoDragDrop(PreviewHost, new DataObject(typeof(SlotDrag), drag), DragDropEffects.Move); }
        finally { HighlightDirection(); }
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

    internal sealed record SaveCheckpoint(RadialConfigurationSnapshot Snapshot, bool AppliedSinceOpen);

    internal SaveCheckpoint? CreateSaveCheckpoint() => HasPendingChanges && snapshot != null
        ? new(snapshot, appliedSinceOpen) : null;

    internal SaveCheckpoint? CreateCurrentCheckpoint() => appliedSinceOpen && snapshot != null
        ? new(snapshot, appliedSinceOpen) : null;

    internal bool RestoreSaveCheckpoint(SaveCheckpoint checkpoint, out string? error)
    {
        error = null;
        if (snapshot == null || draft == null) return false;
        try
        {
            // Restore only if the file is still the version written by this window.
            var restored = RadialConfigurationStore.ForCurrentUser().Save(checkpoint.Snapshot.Configuration, snapshot.ETag);
            snapshot = restored;
            draft = draft with { Revision = restored.Configuration.Revision };
            appliedSinceOpen = checkpoint.AppliedSinceOpen;
            if (Application.Current is App app) app.ReloadRadial();
            StatusText.Text = "设置保存失败，轮盘配置已恢复。";
            return true;
        }
        catch (Exception ex)
        {
            error = "设置保存失败，轮盘回滚失败，请检查轮盘配置：" + ex.Message;
            return false;
        }
    }

    internal bool ApplyDraft(out string? error)
    {
        error = null;
        if (draft == null || snapshot == null) { error = "轮盘配置未载入。"; return false; }
        if (!HasPendingChanges) return true;
        bool enabled = EnabledBox.IsChecked == true;
        int trigger = (TriggerBox.SelectedItem as TriggerChoice)?.Value ?? 0;
        if (enabled && (!RadialTriggers.IsSupported(trigger) ||
            RadialTriggers.Conflicts(trigger, panelDraft ?? AppStateManager.OpenMainWindowConditions)))
        {
            StatusText.Text = error = "请选择未被面板占用的触发按键。";
            return false;
        }
        try
        {
            var known = actions.ToHashSet();
            draft = RadialLayoutResolver.RemoveInvalid(catalog.Resolve(draft), known.Contains);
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
