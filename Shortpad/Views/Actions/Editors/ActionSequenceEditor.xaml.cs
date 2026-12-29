using System.Collections.ObjectModel;
using System.Text.Json;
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
    private sealed record Choice(string Id, string Label, ButtonData Data);
    private sealed record Row(SequenceStep Step, string Label);
    private readonly AddActionWindow owner;
    private Choice[] choices = [];
    private bool initialized;
    private readonly ObservableCollection<Row> ordered = [];

    public ActionSequenceEditor(AddActionWindow owner)
    {
        this.owner = owner;
        InitializeComponent();
        Ordered.ItemsSource = ordered;
    }

    public ActionType GetActionType() => ActionType.ActionSequence;
    public string GetLocation() => ordered.Count == 0 ? "" : SequenceSteps.Encode(ordered.Select(c => c.Step));
    public string GetData1() => FailureNotice.IsChecked == false ? "silent" : "";
    public string GetData2() => ShowProgress.IsChecked == true ? "progress" : "";
    public string GetData3() => "";

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (initialized) return;
        choices = new ButtonDatabase().GetAllButtons().Where(x => x.Data.ActionType != null &&
            Guid.TryParseExact(x.Data.ActionUid, "N", out _) && x.Data.ActionUid != owner.InitialActionData?.ActionUid)
            .GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => g.First()).Select(x => new Choice(x.Data.ActionUid, x.Data.Title + " · " + x.TableName, x.Data)).ToArray();
        initialized = true;
        Available.ItemsSource = choices;
        if (owner.InitialActionData is { ActionType: ActionType.ActionSequence } initial)
        {
            FailureNotice.IsChecked = initial.Data1 != "silent";
            ShowProgress.IsChecked = initial.Data2 == "progress";
            if (SequenceSteps.TryDecode(initial.Location, out var steps))
                foreach (var step in steps) ordered.Add(ToRow(step));
            else InvalidDataHint.Visibility = Visibility.Visible;
        }
        Update();
    }

    private Row ToRow(SequenceStep step) => step.Inline is { } data
        ? new(step, data.Title + " · 内部步骤")
        : new(step, choices.FirstOrDefault(c => c.Id == step.ReferenceId)?.Label ?? "已失效 · " + step.ReferenceId);

    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        if (Available != null) Available.ItemsSource = choices.Where(c => c.Label.Contains(Filter.Text, StringComparison.CurrentCultureIgnoreCase));
    }

    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (Available.SelectedItem is Choice c) Add(new(c.Id, null));
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        if (Available.SelectedItem is not Choice c || !SequenceSteps.IsInlineType(c.Data.ActionType)) return;
        var copy = JsonSerializer.Deserialize<ButtonData>(JsonSerializer.Serialize(c.Data))!;
        copy.ActionUid = Guid.NewGuid().ToString("N");
        copy.ButtonID = 0;
        Add(new(null, copy));
    }

    private void Add(SequenceStep step)
    {
        if (ordered.Count >= 100) return;
        ordered.Add(ToRow(step));
        Ordered.SelectedIndex = ordered.Count - 1;
        InvalidDataHint.Visibility = Visibility.Collapsed;
        Update();
    }

    private void NewClick(object sender, RoutedEventArgs e) => EditInline(null);

    private void EditClick(object sender, RoutedEventArgs e)
    {
        if (Ordered.SelectedItem is Row { Step.Inline: { } data }) EditInline(data);
    }

    private void EditInline(ButtonData? initial)
    {
        if (ordered.Count >= 100 && initial == null) return;
        var dialog = new AddActionWindow(0, "", initial == null ? 1 : 0, true, initial)
        { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.InlineResult is not { } result) return;
        var row = ToRow(new(null, result));
        if (initial != null && Ordered.SelectedIndex >= 0) ordered[Ordered.SelectedIndex] = row;
        else Add(row.Step);
        Update();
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
