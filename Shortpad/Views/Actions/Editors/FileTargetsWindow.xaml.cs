using System.Collections.ObjectModel;
using System.Windows;
using Shortpad.Contracts.Models;
using Shortpad.Helpers.UI;

namespace Shortpad.Views.Actions.Editors;

public partial class FileTargetsWindow : Window
{
    public sealed class Row
    {
        public string Path { get; set; } = "";
        public string? Arguments { get; set; }
        public string? WorkingDirectory { get; set; }
    }

    private readonly ObservableCollection<Row> rows;
    public IReadOnlyList<FileTarget> Targets => rows.Select(r => new FileTarget(r.Path.Trim(), r.Arguments, r.WorkingDirectory)).ToArray();

    public FileTargetsWindow(IEnumerable<FileTarget> targets)
    {
        InitializeComponent();
        AppThemeHelper.AttachWindow(this);
        rows = new(targets.Select(t => new Row { Path = t.Path, Arguments = t.Arguments, WorkingDirectory = t.WorkingDirectory }));
        if (rows.Count == 0) rows.Add(new());
        TargetsGrid.ItemsSource = rows;
        TargetsGrid.SelectedIndex = 0;
    }

    private void AddClick(object sender, RoutedEventArgs e) { rows.Add(new()); TargetsGrid.SelectedIndex = rows.Count - 1; }
    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        int index = TargetsGrid.SelectedIndex;
        if (index >= 0 && rows.Count > 1) { rows.RemoveAt(index); TargetsGrid.SelectedIndex = Math.Min(index, rows.Count - 1); }
    }
    private void Move(int delta)
    {
        TargetsGrid.CommitEdit();
        int index = TargetsGrid.SelectedIndex, next = index + delta;
        if (index < 0 || next < 0 || next >= rows.Count) return;
        rows.Move(index, next);
        TargetsGrid.SelectedIndex = next;
    }
    private void UpClick(object sender, RoutedEventArgs e) => Move(-1);
    private void DownClick(object sender, RoutedEventArgs e) => Move(1);
    private void AcceptClick(object sender, RoutedEventArgs e)
    {
        TargetsGrid.CommitEdit();
        TargetsGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
        if (rows.Any(r => string.IsNullOrWhiteSpace(r.Path)))
        {
            MessageBox.Show(this, "请填写每个目标的路径。", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }
}
