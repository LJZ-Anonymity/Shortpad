using System.Collections.ObjectModel;
using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using System.ComponentModel;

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

    /// <summary>
    /// 单个动作格位。实现属性通知，使模板绑定的内容与背景能随数据变化刷新。
    /// Table / ButtonId 可变：翻页时按位置复用同一批格位对象，
    /// 从而让 ItemsControl 复用容器而不是整体重建，避免滚动时卡顿。
    /// </summary>
    internal sealed class ActionSlotViewModel(int buttonId, int row, int column, ButtonData? data)
        : INotifyPropertyChanged
    {
        private ButtonData? _data = data;
        private string _table = string.Empty;
        private int _buttonId = buttonId;

        public string Table
        {
            get => _table;
            internal set
            {
                if (_table == value) return;
                _table = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Table)));
            }
        }

        public int ButtonId
        {
            get => _buttonId;
            internal set
            {
                if (_buttonId == value) return;
                _buttonId = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ButtonId)));
            }
        }

        public int Row { get; } = row;
        public int Column { get; } = column;

        public ButtonData? Data
        {
            get => _data;
            internal set
            {
                if (ReferenceEquals(_data, value)) return;
                _data = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Data)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// 分页圆点。选中状态由所在区域的当前页决定，并通过属性通知驱动模板刷新。
    /// 这样初始渲染与翻页走同一条路径，不依赖容器是否已生成。
    /// </summary>
    internal sealed class ActionPageItemViewModel(int index) : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int Index { get; } = index;

        public bool IsSelected
        {
            get => _isSelected;
            internal set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    internal sealed record ActionSlotData(int ButtonId, ButtonData? Data);

    internal sealed record ActionPageSnapshot(int Index, string Title, IReadOnlyList<ActionSlotData> Slots);

    internal sealed class ActionRegionViewModel(IMainWindowDataSource source, bool isGlobal, string initialTable)
        : INotifyPropertyChanged
    {
        public const int Columns = 4;

        private readonly Dictionary<int, ActionPageSnapshot> _pages = new();

        public bool IsGlobal { get; } = isGlobal;
        public int Rows => IsGlobal ? 3 : 4;
        public string Table { get; private set; } = initialTable;
        public int PageCount { get; private set; } = 1;
        public ActionPageSnapshot? CurrentPage { get; private set; }
        public int PageIndex => CurrentPage?.Index ?? 0;

        /// <summary>当前页的格位集合，供 ItemsControl 绑定</summary>
        public ObservableCollection<ActionSlotViewModel> Slots { get; } = new();

        /// <summary>分页圆点集合，共 0 或 PageCount 个</summary>
        public ObservableCollection<ActionPageItemViewModel> Pages { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;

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

            SetCurrentPage(page);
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

            // 快照是历史数据，实时对象在 Slots 里；按当前页决定是否命中
            if (page.Index != PageIndex) return null;

            var latest = source.GetButton(Table, buttonId);

            // 只改 Slots 里的对象是不够的：翻走再切回来时 SelectPage 会直接复用
            // _pages 里的快照，删除过的动作会重新出现。快照必须一起更新。
            if (UpdateSnapshot(page, buttonId, latest) is { } next)
            {
                _pages[page.Index] = next;
                CurrentPage = next;
            }

            var slot = Slots.FirstOrDefault(item => item.ButtonId == buttonId);
            if (slot != null)
                slot.Data = latest;

            return slot;
        }

        /// <summary>
        /// 用新数据替换快照中的单个格位，返回新快照；该格位不在快照里时返回 null。
        /// 快照按不可变对象设计，这里复制一份而不是就地改写，避免与已发出的通知互相干扰。
        /// </summary>
        private static ActionPageSnapshot? UpdateSnapshot(ActionPageSnapshot page, int buttonId, ButtonData? data)
        {
            int index = -1;
            for (int i = 0; i < page.Slots.Count; i++)
            {
                if (page.Slots[i].ButtonId != buttonId) continue;
                index = i;
                break;
            }
            if (index < 0) return null;

            var slots = page.Slots.ToArray();
            slots[index] = new ActionSlotData(buttonId, data);
            return page with { Slots = slots };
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
            SetCurrentPage(page);
            RaisePropertyChanged(nameof(Table));
            RaisePropertyChanged(nameof(PageCount));
            SyncPageItems();
        }

        /// <summary>
        /// 切换当前页并把格位同步到绑定集合。
        /// 集合长度固定，按位置原地更新每个格位的字段：
        /// 容器因此可以复用，翻页不会重建整套控件。
        /// </summary>
        private void SetCurrentPage(ActionPageSnapshot page)
        {
            CurrentPage = page;

            if (Slots.Count != page.Slots.Count)
            {
                Slots.Clear();
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    var cell = page.Slots[i];
                    // Table 必须在这里一并设置：这是首次渲染的必经路径（容器尚未生成），
                    // 漏掉会让格位的 Table 一直是空串，右键菜单拿到的表名因此丢失，
                    // 删除动作时又因表名为空直接失败。
                    Slots.Add(new ActionSlotViewModel(cell.ButtonId, i / Columns, i % Columns, cell.Data)
                    {
                        Table = Table
                    });
                }
            }
            else
            {
                for (int i = 0; i < page.Slots.Count; i++)
                {
                    var cell = page.Slots[i];
                    var slot = Slots[i];
                    slot.Table = Table;
                    slot.ButtonId = cell.ButtonId;
                    slot.Data = cell.Data;
                }
            }

            RaisePropertyChanged(nameof(CurrentPage));
            RaisePropertyChanged(nameof(PageIndex));
            SyncPageItems();
        }

        private void SyncPageItems()
        {
            int expected = PageCount <= 1 ? 0 : PageCount;
            if (Pages.Count != expected)
            {
                Pages.Clear();
                for (int i = 0; i < expected; i++) Pages.Add(new ActionPageItemViewModel(i));
            }

            // 无论集合是否重建，都要把选中状态与当前页对齐。
            // 初始渲染时容器尚未生成，靠模板绑定 IsSelected 才能正确显示选中态。
            foreach (var item in Pages)
                item.IsSelected = item.Index == PageIndex;
        }

        private void RaisePropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private ActionPageSnapshot LoadPage(string table, int index)
        {
            var data = source.GetButtons(table, index);
            var slots = new ActionSlotData[Rows * Columns];
            for (int row = 0; row < Rows; row++)
            {
                for (int column = 0; column < Columns; column++)
                {
                    int id = index * 100 + (row + 1) * 10 + column + 1;
                    data.TryGetValue(id, out var button);
                    slots[row * Columns + column] = new ActionSlotData(id, button);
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