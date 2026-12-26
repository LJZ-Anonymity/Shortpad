using System.Globalization;
using System.Windows.Data;

namespace Shortpad.Views.Settings.Integration.Mcp;

public sealed class McpAccessModeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int mode && int.TryParse(parameter?.ToString(), out int option) && mode == option;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
