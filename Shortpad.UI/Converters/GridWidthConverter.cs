namespace Shortpad.UI.Converters
{
    /// <summary>
    /// 根据按钮大小、间隙与列数计算 Grid 宽度。
    /// 实际算法见 <see cref="GridLengthFromCellsConverter"/>。
    /// </summary>
    public class GridWidthConverter : GridLengthFromCellsConverter
    {
        protected override int DefaultCount => 4;
    }
}
