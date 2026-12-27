using System.Runtime.InteropServices;
using Shortpad.Windows.AddWindows;
using Shortpad.Contracts.Models;
using Shortpad.Services.Actions;
using System.Windows.Controls;
using Shortpad.Database.Core;
using Shortpad.Models;
using System.Windows;

namespace Shortpad.Views.Actions.Editors;

public partial class CommandEditor : UserControl, IActionEditor
{
    private readonly AddActionWindow window;
    private bool loaded;

    public CommandEditor(AddActionWindow window)
    {
        this.window = window;
        InitializeComponent();
    }

    public ActionType GetActionType() => ActionType.ExecuteCommand;
    public string GetLocation() => CommandBox.Text;
    public string GetData1() => (AdminBox.IsChecked == true).ToString();
    public string GetData2() => "";
    public string GetData3() => "";

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (loaded) return;
        if (window.Choice == 0)
        {
            using var db = new ButtonDatabase();
            var data = db.GetButtonDataByID(window.ButtonID, window.TableName);
            if (data?.ActionType == ActionType.ExecuteCommand)
            {
                CommandBox.Text = data.Location;
                AdminBox.IsChecked = bool.TryParse(data.Data1, out bool admin) && admin;
                window.TitleTextBox.Text = data.Title;
                window.DescriptionTextBox.Text = data.Description;
                if (!string.IsNullOrEmpty(data.ImagePath))
                {
                    window.SetButtonImage(data.ImagePath);
                    window.iconPath = data.ImagePath;
                }
            }
        }
        loaded = true;
        UpdateState();
    }

    private void CommandChanged(object sender, TextChangedEventArgs e)
    {
        if (loaded) UpdateState();
    }

    private void OpenMenu(object sender, RoutedEventArgs e) => CommandPopup.IsOpen = true;

    private void PasteCommand(object sender, RoutedEventArgs e)
    {
        CommandPopup.IsOpen = false;
        try
        {
            if (!Clipboard.ContainsText()) return;
            string text = Clipboard.GetText().TrimEnd('\r', '\n');
            if (!CommandActionRunner.IsValid(text))
            {
                Hint.Text = "剪贴板中需要是单行命令。";
                return;
            }
            CommandBox.Text = text;
            Hint.Text = "已从剪贴板粘贴命令。";
        }
        catch (ExternalException) { Hint.Text = "无法读取剪贴板，请重试。"; }
    }

    private void UpdateState() => window.UpdateSaveAvailability(ActionType.ExecuteCommand,
        CommandActionRunner.IsValid(GetLocation()) ? GetLocation() : null);
}