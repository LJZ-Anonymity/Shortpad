using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows;

namespace Shortpad.UserControls.SettingWindow.Auxiliary_Functions
{
    public partial class McpControl : UserControl
    {
        private static readonly Regex NonDigitRegex = new(@"[^0-9]+");
        private readonly McpViewModel _viewModel;
        private bool _syncingToken;

        public McpControl()
        {
            InitializeComponent();
            _viewModel = new McpViewModel();
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            DataContext = _viewModel;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(McpViewModel.AccessToken) && !_syncingToken)
            {
                _syncingToken = true;
                TokenPasswordBox.Password = _viewModel.AccessToken;
                _syncingToken = false;
            }
        }

        private void TokenPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingToken) return;
            _syncingToken = true;
            _viewModel.AccessToken = TokenPasswordBox.Password;
            _syncingToken = false;
        }

        private void DangerousActionCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox { IsChecked: true } checkBox) return;
            if (checkBox.Tag is not string displayName || string.IsNullOrWhiteSpace(displayName)) return;

            var result = MessageBox.Show(
                $"“{displayName}”属于高危动作，开启后可能对本地文件或系统状态造成不可逆影响。\n\n确定要启用吗？",
                "高危动作确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
            {
                checkBox.IsChecked = false;
            }
        }

        private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = NonDigitRegex.IsMatch(e.Text);
        }

        private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(typeof(string)))
            {
                var text = e.DataObject.GetData(typeof(string)) as string ?? string.Empty;
                if (NonDigitRegex.IsMatch(text))
                {
                    e.CancelCommand();
                }
            }
            else
            {
                e.CancelCommand();
            }
        }

        private void SelectAll_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                tb.SelectAll();
            }
        }
    }
}