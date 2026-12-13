using System.Globalization;
using System.Windows.Data;

namespace Shortpad.UI.Converters
{
    /// <summary>
    /// 按"单元尺寸 + 间隙 + 数量"计算总长度的基类。
    /// 宽与高只是默认数量不同、算法完全一致，因此共用这里的实现。
    /// values[0] 为单元尺寸，values[1] 为间隙，ConverterParameter 为数量。
    /// </summary>
    public abstract class GridLengthFromCellsConverter : IMultiValueConverter
    {
        /// <summary>未提供 ConverterParameter 时使用的数量</summary>
        protected abstract int DefaultCount { get; }

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 2
                || !double.TryParse(values[0]?.ToString(), out double cellSize)
                || !double.TryParse(values[1]?.ToString(), out double gap))
                return 0.0;

            int count = DefaultCount;
            if (parameter != null && int.TryParse(parameter.ToString(), out int parsed)) count = parsed;

            return cellSize * count + gap * (count - 1);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
