using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;

namespace Shortpad.Windows.MainWindows
{
    internal interface IMainWindowDataSource
    {
        bool TableExists(string table);
        int GetPageCount(string table);
        string? GetPageTitle(string table, int pageIndex);
        IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex);
        ButtonData? GetButton(string table, int buttonId);
        bool ShouldReturnToFirstPage(string table);
        Appearance? GetAppearance(bool isDarkMode);
        Convention? GetConventions();
    }

    internal sealed class ActionSlotViewModel(string table, int buttonId, int row, int column, ButtonData? data)
    {
        public string Table { get; } = table;
        public int ButtonId { get; } = buttonId;
        public int Row { get; } = row;
        public int Column { get; } = column;
        public ButtonData? Data { get; internal set; } = data;
    }

    internal sealed record ActionPageSnapshot(int Index, string Title, IReadOnlyList<ActionSlotViewModel> Slots);

    internal sealed class ActionRegionViewModel(IMainWindowDataSource source, bool isGlobal, string initialTable)
    {
        public const int Columns = 4;

        private readonly Dictionary<int, ActionPageSnapshot> _pages = new();

        public bool IsGlobal { get; } = isGlobal;
        public int Rows => IsGlobal ? 3 : 4;
        public string Table { get; private set; } = initialTable;
        public int PageCount { get; private set; } = 1;
        public ActionPageSnapshot? CurrentPage { get; private set; }
        public int PageIndex => CurrentPage?.Index ?? 0;

        public void OpenScene(string table, int requestedIndex = 0, bool loop = false)
        {
            int count = Math.Max(1, source.GetPageCount(table));
            ReplacePages(table, count, AdjustPageIndex(requestedIndex, count, loop) ?? 0);
        }

        public bool SelectPage(int requestedIndex, bool loop = false)
        {
            if (AdjustPageIndex(requestedIndex, PageCount, loop) is not int index || CurrentPage?.Index == index)
                return false;

            if (!_pages.TryGetValue(index, out var page))
            {
                page = LoadPage(Table, index);
                _pages.Add(index, page);
            }

            CurrentPage = page;
            return true;
        }

        public bool MovePage(int direction, bool loop) =>
            direction != 0 && SelectPage(PageIndex + Math.Sign(direction), loop);

        public void RefreshPages(bool pageCountChanged)
        {
            int count = pageCountChanged ? Math.Max(1, source.GetPageCount(Table)) : PageCount;
            ReplacePages(Table, count, Math.Min(PageIndex, count - 1));
        }

        public ActionSlotViewModel? RefreshSlot(int buttonId)
        {
            if (!_pages.TryGetValue(buttonId / 100, out var page)) return null;

            var slot = page.Slots.FirstOrDefault(item => item.ButtonId == buttonId);
            if (slot != null)
                slot.Data = source.GetButton(Table, buttonId);

            return slot;
        }

        public bool ReturnToFirstPageOnHide() =>
            PageIndex > 0 && source.ShouldReturnToFirstPage(Table) && SelectPage(0);

        private void ReplacePages(string table, int count, int index)
        {
            var page = LoadPage(table, index);
            _pages.Clear();
            _pages.Add(index, page);
            Table = table;
            PageCount = count;
            CurrentPage = page;
        }

        private ActionPageSnapshot LoadPage(string table, int index)
        {
            var data = source.GetButtons(table, index);
            var slots = new ActionSlotViewModel[Rows * Columns];
            for (int row = 0; row < Rows; row++)
            {
                for (int column = 0; column < Columns; column++)
                {
                    int id = index * 100 + (row + 1) * 10 + column + 1;
                    data.TryGetValue(id, out var button);
                    slots[row * Columns + column] = new ActionSlotViewModel(table, id, row, column, button);
                }
            }

            return new ActionPageSnapshot(index, source.GetPageTitle(table, index) ?? "common", slots);
        }

        private static int? AdjustPageIndex(int index, int count, bool loop)
        {
            if (index < 0) return loop ? count - 1 : null;
            if (index >= count) return loop ? 0 : null;
            return index;
        }
    }
}