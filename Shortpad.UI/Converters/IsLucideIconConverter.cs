using System.Globalization;
using System.Windows.Media;
using System.Windows.Data;
using Shortpad.UI.Media;

namespace Shortpad.UI.Converters;

/// <summary>Recognizes the shared built-in icons by identity, without recoloring user images.</summary>
public sealed class IsLucideIconConverter : IValueConverter
{
    private static readonly HashSet<ImageSource> Icons = typeof(LucideIcons)
        .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(property => typeof(ImageSource).IsAssignableFrom(property.PropertyType))
        .Select(property => (ImageSource)property.GetValue(null)!)
        .ToHashSet<ImageSource>(ReferenceEqualityComparer.Instance);

    public static bool IsBuiltIn(ImageSource? image) => image != null && Icons.Contains(image);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is ImageSource image && IsBuiltIn(image);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
