using System.Windows;
using System.Windows.Controls;
using Shortpad.Contracts.Models;
using Shortpad.Models;
using Shortpad.Windows.AddWindows;

namespace Shortpad.Views.Actions.Editors;

public partial class TextSnippetEditor : UserControl, IActionEditor
{
    private readonly AddActionWindow owner;
    private bool initialized;
    public TextSnippetEditor(AddActionWindow owner) { this.owner = owner; InitializeComponent(); }
    public ActionType GetActionType() => ActionType.TextSnippet;
    public string GetLocation() => SnippetText.Text;
    public string GetData1() => ModeBox.SelectedIndex == 1 ? "paste" : "copy";
    public string GetData2() => "";
    public string GetData3() => "";
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (initialized) return;
        initialized = true;
        if (owner.InitialActionData is { ActionType: ActionType.TextSnippet } data)
        { SnippetText.Text = data.Location; ModeBox.SelectedIndex = data.Data1 == "paste" ? 1 : 0; }
    }
    private void Changed(object sender, TextChangedEventArgs e) => owner?.UpdateSaveAvailability(ActionType.TextSnippet, SnippetText?.Text);
}
