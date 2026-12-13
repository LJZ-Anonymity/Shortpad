using Shortpad.Database.Core;

namespace Shortpad.Managers
{
    /// <summary>
    /// 动作页用例的执行结果。窗口据此决定提示文案与刷新范围，
    /// 业务判断不再散落在事件处理器里。
    /// </summary>
    public enum ActionPageResult
    {
        Success,
        ReachedLimit,
        NotFound,
        NoChange,
    }

    /// <summary>
    /// 动作页的新增、删除与交换。
    /// 只编排数据层调用与规则判断，不引用 Window 或任何控件，
    /// 因此核心流程可以不创建窗口直接测试。
    /// </summary>
    public sealed class ActionPageManager : IDisposable
    {
        /// <summary>单个场景允许的动作页上限</summary>
        public const int MaxPageCount = 10;

        private readonly ButtonDatabase _buttons = new();
        private readonly ActionPageDatabase _pages = new();

        /// <summary>
        /// 新动作页的默认名称。各场景命名习惯不同，规则集中在这里。
        /// </summary>
        public string BuildDefaultName(string table, int pageIndex)
        {
            var scene = _pages.GetSceneData(table);
            return table switch
            {
                "_global" => "默认全局动作页",
                "common" => "默认",
                "desktop" => $"桌面 #{pageIndex}",
                "taskbar" => $"任务栏 #{pageIndex}",
                _ => $"{scene?.SceneName} #{pageIndex}",
            };
        }

        /// <summary>
        /// 新增一个动作页。达到上限时不改动数据。
        /// </summary>
        /// <param name="table">场景表名</param>
        /// <param name="currentCount">当前页数，由调用方按界面状态传入</param>
        public ActionPageResult AddPage(string table, int currentCount)
        {
            if (currentCount >= MaxPageCount) return ActionPageResult.ReachedLimit;

            // 空场景要补齐按钮表与动作页表，否则后续写入无表可用
            if (currentCount == 0)
            {
                _buttons.CreateButtonTable(table);
                _pages.CreateActionPageTable(table);
                _pages.UpdateSceneCount(table, 1);
                _pages.UpdateActionPageTable(table, $"{table}0", BuildDefaultName(table, 0));
                return ActionPageResult.Success;
            }

            _pages.UpdateSceneCount(table, currentCount + 1);
            _pages.UpdateActionPageTable(table, table + currentCount, BuildDefaultName(table, currentCount));
            return ActionPageResult.Success;
        }

        /// <summary>
        /// 删除指定动作页。
        /// 索引重排与 SceneCount 递减由数据层在同一个事务内完成，
        /// 这里只负责判断边界以及删空后清表。
        /// </summary>
        public ActionPageResult DeletePage(string table, int pageIndex, int currentCount)
        {
            if (pageIndex < 0 || pageIndex >= currentCount) return ActionPageResult.NotFound;

            _buttons.DeletePageOfButtons(table, pageIndex);
            _pages.DeleteActionPage(table, pageIndex);

            // 删到一页不剩时连表一起清理，避免留下空表
            if (currentCount - 1 <= 0)
            {
                _buttons.DeleteButtonTable(table);
                _pages.DeleteActionPageTable(table);
                _pages.UpdateSceneCount(table, 0);
            }

            return ActionPageResult.Success;
        }

        /// <summary>
        /// 交换两个动作页的位置。索引相同时不做任何写入。
        /// </summary>
        public ActionPageResult SwapPages(string table, int sourceIndex, int targetIndex)
        {
            if (sourceIndex == targetIndex) return ActionPageResult.NoChange;
            if (sourceIndex < 0 || targetIndex < 0) return ActionPageResult.NotFound;

            // 按钮与动作页分属两个库，无法置于单一事务；
            // 先换按钮再换页，中途失败时以按钮状态为准更不容易丢数据。
            _buttons.SwapButtonAValues(table, sourceIndex, targetIndex);
            _pages.SwapActionPage(table, sourceIndex, targetIndex);
            return ActionPageResult.Success;
        }

        public void Dispose() => _buttons.Dispose();
    }
}
