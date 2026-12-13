namespace Shortpad.UI.Converters
{
    /// <summary>
    /// 根据按钮大小、间隙与行数计算 Grid 高度。
    /// 实际算法见 <see cref="GridLengthFromCellsConverter"/>。
    /// </summary>
    public class GridHeightConverter : GridLengthFromCellsConverter
    {
        protected override int DefaultCount => 3;
    }
}
