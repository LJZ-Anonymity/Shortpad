using ShapePath = System.Windows.Shapes.Path;
using System.Windows.Controls.Primitives;
using Shortpad.Windows.MainWindows;
using Shortpad.Helpers.Platform;
using Shortpad.Models.Settings;
using Shortpad.Services.Radial;
using Shortpad.Input;
using System.Windows.Threading;
using Shortpad.Views.Settings;
using System.Windows.Controls;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using System.Reflection;
using System.Windows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class RadialSettingsLayoutTests
{
    [Theory]
    [InlineData(0, 8, false)]
    [InlineData(0, 16, false)]
    [InlineData(3, 11, true)]
    [InlineData(3, 19, true)]
    public void SwapAcrossRings_PreservesActionAfterSaveAndReload(int from, int to, bool scene)
    {
        WpfTestHost.Run(() =>
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var page = new RadialSettingsControl();
            var type = typeof(RadialSettingsControl);
            var action = new RadialActionRef("common", 1, new string('A', 64), "测试动作");
            var config = RadialConfiguration.Default();
            config.Global[from] = action;
            if (!scene)
            {
                var common = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
                common[to] = new(RadialSlotMode.Disabled);
                config.Scenes["common"] = common;
            }
            var actions = (List<RadialActionRef>)type.GetField("actions", flags)!.GetValue(page)!;
            actions.Add(action);
            type.GetField("draft", flags)!.SetValue(page, config);
            if (scene) type.GetField("editingScene", flags)!.SetValue(page, "editor");
            type.GetMethod("RenderPreview", flags)!.Invoke(page, null);
            type.GetMethod("SwapSlots", flags)!.Invoke(page, [from, to]);
            var draft = (RadialConfiguration)type.GetField("draft", flags)!.GetValue(page)!;
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "shortpad-radial-swap-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new RadialConfigurationStore(System.IO.Path.Combine(dir, "radial.json"));
                store.Save(draft, null);
                var saved = store.Load().Configuration;
                var resolved = RadialLayoutResolver.Resolve(saved.Revision, 1, saved.Global,
                    scene ? saved.Scenes["editor"] : null, a => a == action,
                    saved.Scenes.GetValueOrDefault("common"));
                Assert.Null(resolved.Slots[from]);
                Assert.Equal(action, resolved.Slots[to]);
                Assert.Equal(1u << to, resolved.EnabledMask);
                if (scene) Assert.Equal(action, saved.Global[from]);
            }
            finally { if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true); }
        });
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    [Fact]
    public void SettingsPage_DisablesConflictingTriggerAndShowsPreview()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        WpfTestHost.Run(() =>
        {
            var previous = AppStateManager.OpenMainWindowConditions;
            AppStateManager.OpenMainWindowConditions = new OpenMainWindow { OpenMainWindowByRightMouseClick_Move = true };
            AppThemeHelper.ApplyTheme(false);
            var window = new SettingWindow { Width = 863, Height = 600, Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Check()
            {
                try
                {
                    window.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    // Settings navigation uses the settings window's draft, which is loaded
                    // independently of AppStateManager when the window is created.
                    window._settingManager.openMainWindowConditions = new OpenMainWindow
                    {
                        OpenMainWindowByRightMouseClick_Move = true
                    };
                    typeof(SettingWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(window, [SettingsPageId.Radial, false, true]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var host = (ContentControl)window.FindName("PageHost");
                    var page = Assert.IsType<RadialSettingsControl>(host.Content);
                    var trigger = (ComboBox)page.FindName("TriggerBox");
                    var right = trigger.Items.Cast<object>().Single(x =>
                        (int)x.GetType().GetProperty("Value")!.GetValue(x)! == RadialTriggers.Right);
                    Assert.False((bool)right.GetType().GetProperty("Available")!.GetValue(right)!);
                    var toggle = (ToggleButton)trigger.Template.FindName("ToggleButton", trigger);
                    var arrow = (ShapePath)toggle.Template.FindName("arrow", toggle);
                    var texts = Descendants<TextBlock>(toggle).ToArray();
                    Assert.True(texts.Any(t => t.Text == "-无-"),
                        "Selected=" + trigger.SelectedItem + "; text=" + string.Join(" | ", texts.Select(t => t.Text)) +
                        "; presenters=" + string.Join(" | ", Descendants<ContentPresenter>(toggle).Select(p => p.Content?.ToString())));
                    var selectedText = texts.Single(t => t.Text == "-无-");
                    Assert.True(selectedText.TranslatePoint(new Point(selectedText.ActualWidth, 0), toggle).X
                        <= arrow.TranslatePoint(new Point(), toggle).X);
                    Assert.NotNull(trigger.ItemContainerStyle.BasedOn);
                    var tabs = (TabControl)page.FindName("Tabs");
                    tabs.SelectedIndex = 1;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.NotNull(page.FindName("SceneList"));
                    // Realize a card with a legacy vector icon in the actual list template.
                    var cardType = typeof(RadialSettingsControl).GetNestedType("ActionChoice", BindingFlags.NonPublic)!;
                    var cards = Array.CreateInstance(cardType, 1);
                    var card = Activator.CreateInstance(cardType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                        null, [new RadialActionRef("test", 1, new string('A', 64), "测试卡片"),
                            "/Resources/Images/Actions/action_open_file.png"], null);
                    cards.SetValue(card, 0);
                    var list = (ListBox)page.FindName("ActionList");
                    list.ItemsSource = cards;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var cardItem = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                    Assert.Contains(Descendants<TextBlock>(cardItem), t => t.Text == "测试卡片");
                    Assert.Contains(Descendants<Shortpad.UI.UserControls.IconImage>(cardItem), i => i.IsVisible);
                    var preview = (Border)page.FindName("PreviewHost");
                    Assert.InRange(preview.ActualWidth, 479, 481);
                    Assert.InRange(preview.ActualHeight, 479, 481);
                    var hit = typeof(RadialSettingsControl).GetMethod("Hit", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    Assert.Equal(0, (int)hit.Invoke(page, [new Point(240, 176)])!);
                    Assert.Equal(8, (int)hit.Invoke(page, [new Point(240, 100)])!);
                    Assert.Equal(16, (int)hit.Invoke(page, [new Point(240, 32)])!);
                    Assert.Equal(10, (int)hit.Invoke(page, [new Point(380, 240)])!);
                    Assert.Equal(-1, (int)hit.Invoke(page, [new Point(240, 240)])!);
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    var actions = (List<RadialActionRef>)typeof(RadialSettingsControl).GetField("actions", flags)!.GetValue(page)!;
                    var action = new RadialActionRef("test", 1, new string('A', 64), "测试");
                    actions.Add(action);
                    typeof(RadialSettingsControl).GetMethod("SetSlot", flags)!
                        .Invoke(page, [2, RadialSlotMode.Action, action]);
                    var draft = (RadialConfiguration)typeof(RadialSettingsControl).GetField("draft", flags)!.GetValue(page)!;
                    Assert.Equal(action, draft.Global[2]);
                    typeof(RadialSettingsControl).GetMethod("SetSlot", flags)!
                        .Invoke(page, [2, RadialSlotMode.Disabled, null]);
                    Assert.Null(draft.Global[2]);
                    AppThemeHelper.ApplyTheme(true);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.True(preview.IsVisible);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Check);
            try
            {
                Dispatcher.PushFrame(frame);
                if (failure != null) throw new Exception("Radial settings layout failed", failure);
            }
            finally
            {
                AppStateManager.OpenMainWindowConditions = previous;
                AppThemeHelper.ApplyTheme(false);
            }
        });
    }
}
