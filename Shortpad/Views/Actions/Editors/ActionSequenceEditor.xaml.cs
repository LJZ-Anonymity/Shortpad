using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Models;
using Shortpad.Services.Actions;
using Shortpad.Windows.AddWindows;

namespace Shortpad.Views.Actions.Editors;

public partial class ActionSequenceEditor : UserControl, IActionEditor
{
    private sealed record Choice(string Id, string Label);
    private readonly AddActionWindow owner;
    private Choice[] choices = [];
    private bool initialized;
    private readonly ObservableCollection<Choice> ordered = [];
    public ActionSequenceEditor(AddActionWindow owner) { this.owner = owner; InitializeComponent(); Ordered.ItemsSource = ordered; }
    public ActionType GetActionType() => ActionType.ActionSequence;
    public string GetLocation() => ordered.Count == 0 ? "" : ActionSequenceFormat.Encode(ordered.Select(c => c.Id));
    public string GetData1() => FailureNotice.IsChecked == false ? "silent" : "";
    public string GetData2() => ShowProgress.IsChecked == true ? "progress" : "";
    public string GetData3() => "";
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (initialized) return;
        var data = new ButtonDatabase().GetAllButtons().Where(x => x.Data.ActionType != null &&
            Guid.TryParseExact(x.Data.ActionUid, "N", out _) && x.Data.ActionUid != owner.InitialActionData?.ActionUid);
        choices = data.GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => g.First()).Select(x => new Choice(x.Data.ActionUid, x.Data.Title + " · " + x.TableName)).ToArray();
        initialized = true;
        Available.ItemsSource = choices;
        if (owner.InitialActionData is { ActionType: ActionType.ActionSequence } initial)
        {
            FailureNotice.IsChecked = initial.Data1 != "silent";
            ShowProgress.IsChecked = initial.Data2 == "progress";
            if (ActionSequenceFormat.TryDecode(initial.Location, out var ids))
            {
                foreach (var id in ids)
                    ordered.Add(choices.FirstOrDefault(c => c.Id == id) ?? new(id, "已失效 · " + id));
            }
            else
            {
                InvalidDataHint.Visibility = Visibility.Visible;
            }
        }
        Update();
    }
    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        if (Available != null) Available.ItemsSource = choices.Where(c => c.Label.Contains(Filter.Text, StringComparison.CurrentCultureIgnoreCase));
    }
    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (Available.SelectedItem is Choice c && ordered.Count < 100)
        {
            ordered.Add(c);
            InvalidDataHint.Visibility = Visibility.Collapsed;
            Update();
        }
    }
    private void RemoveClick(object sender, RoutedEventArgs e)
    { if (Ordered.SelectedIndex >= 0) { ordered.RemoveAt(Ordered.SelectedIndex); Update(); } }
    private void Move(int delta)
    {
        int from = Ordered.SelectedIndex, to = from + delta;
        if (from < 0 || to < 0 || to >= ordered.Count) return;
        ordered.Move(from, to); Ordered.SelectedIndex = to; Update();
    }
    private void UpClick(object sender, RoutedEventArgs e) => Move(-1);
    private void DownClick(object sender, RoutedEventArgs e) => Move(1);
    private void Update() => owner.UpdateSaveAvailability(ActionType.ActionSequence, GetLocation());
}
