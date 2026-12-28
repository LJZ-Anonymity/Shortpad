using System.Windows;
using System.Windows.Controls;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Models;
using Shortpad.Windows.AddWindows;

namespace Shortpad.Views.Actions.Editors;

public partial class ActionPageEditor : UserControl, IActionEditor
{
    private readonly AddActionWindow owner;
    private bool loaded;
    public ActionPageEditor(AddActionWindow owner) { this.owner = owner; InitializeComponent(); }
    public ActionType GetActionType() => ActionType.OpenActionPage;
    public string GetLocation() => GetData1();
    public string GetData1() => (SceneBox.SelectedItem as SceneData)?.SceneTag ?? "";
    public string GetData2() => PageBox.SelectedItem?.ToString() ?? "";
    public string GetData3() => "";

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (loaded) return;
        loaded = true;
        var initial = owner.InitialActionData;
        SceneBox.ItemsSource = new ActionPageDatabase().GetAllSceneData().Where(s => s.SceneCount > 0).ToArray();
        SceneBox.SelectedItem = SceneBox.Items.Cast<SceneData>().FirstOrDefault(s => s.SceneTag == initial?.Data1)
            ?? SceneBox.Items.Cast<SceneData>().FirstOrDefault();
        if (int.TryParse(initial?.Data2, out int page) && page >= 1 && page <= PageBox.Items.Count)
            PageBox.SelectedItem = page;
        if (initial == null && SceneBox.SelectedItem is SceneData scene && string.IsNullOrWhiteSpace(owner.TitleTextBox.Text))
            owner.TitleTextBox.Text = scene.SceneName + " 1";
    }
    private void SceneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageBox == null) return;
        PageBox.ItemsSource = SceneBox.SelectedItem is SceneData scene ? Enumerable.Range(1, scene.SceneCount).ToArray() : [];
        if (PageBox.Items.Count > 0) PageBox.SelectedIndex = 0;
    }
    private void PageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loaded && SceneBox.SelectedItem is SceneData && PageBox.SelectedItem != null)
            owner.UpdateSaveAvailability(ActionType.OpenActionPage, GetLocation());
    }
}
