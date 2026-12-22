using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Internal;
using Shortpad.Managers;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.Menus;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class ActionPasteTests
{
    [Theory]
    [InlineData(12, false, false)]
    [InlineData(111, false, false)]
    [InlineData(12, true, false)]
    [InlineData(111, true, false)]
    [InlineData(12, false, true)]
    [InlineData(111, false, true)]
    public void Paste_RefreshesSourceAndTargetImmediately(int targetId, bool withMainWindow, bool copy)
    {
        WpfTestHost.Run(() =>
        {
            using var scene = new PasteScene();
            scene.Put(11, "源动作");
            var manager = new ActionPageManageWindow(scene.Table);
            MainWindow? main = null;
            string previousScene = AppStateManager.CommonState;
            try
            {
                AppStateManager.CommonState = scene.Table;
                if (withMainWindow)
                {
                    main = new MainWindow();
                    main.Initialize();
                    var vm = Assert.IsType<MainWindowViewModel>(main.DataContext);
                    if (targetId / 100 != 0) Assert.True(vm.Common.SelectPage(targetId / 100));
                }

                var source = FindButton(manager, 11);
                var target = FindButton(manager, targetId);
                var emptyBackground = target.Background;
                var occupiedBackground = source.Background;
                Assert.NotNull(source.Content);
                Assert.NotNull(source.ToolTip);
                Assert.Null(target.Tag);

                Paste(scene.Table, 11, scene.Table, targetId,
                    copy ? InternalCommandType.CopyAction : InternalCommandType.CutAction);

                // 不泵 Dispatcher：按钮必须在点击返回时完成刷新。
                if (copy) Assert.Equal("源动作", Assert.IsType<ButtonData>(source.Tag).Title);
                else
                {
                    Assert.Null(source.Tag);
                    Assert.Null(source.Content);
                    Assert.Null(source.ToolTip);
                    Assert.Same(emptyBackground, source.Background);
                }
                Assert.Equal("源动作", Assert.IsType<ButtonData>(target.Tag).Title);
                Assert.NotNull(target.Content);
                Assert.NotNull(target.ToolTip);
                Assert.Same(occupiedBackground, target.Background);
                Assert.Equal(copy, scene.Buttons.GetButtonDataByID(11, scene.Table) != null);
                Assert.Equal("源动作", scene.Buttons.GetButtonDataByID(targetId, scene.Table)?.Title);

                if (main != null)
                {
                    var vm = Assert.IsType<MainWindowViewModel>(main.DataContext);
                    Assert.Equal("源动作", vm.Common.Slots.Single(slot => slot.ButtonId == targetId).Data?.Title);
                    if (targetId / 100 != 0) Assert.True(vm.Common.SelectPage(0));
                    Assert.Equal(copy, vm.Common.Slots[0].Data != null);
                }

                DrainRefreshes();
                Assert.Equal(copy, source.Tag != null);
                Assert.Equal("源动作", Assert.IsType<ButtonData>(target.Tag).Title);
            }
            finally
            {
                main?.Close();
                manager.Close();
                DrainRefreshes();
                AppStateManager.CommonState = previousScene;
            }
        });
    }

    [Fact]
    public void CutAcrossScenes_RefreshesBothManagersWithoutUsingTheOtherScenesPageIndex()
    {
        WpfTestHost.Run(() =>
        {
            using var sourceScene = new PasteScene();
            using var targetScene = new PasteScene(pageCount: 1);
            sourceScene.Put(111, "跨场景源动作");
            var sourceManager = new ActionPageManageWindow(sourceScene.Table);
            var targetManager = new ActionPageManageWindow(targetScene.Table);
            try
            {
                var source = FindButton(sourceManager, 111);
                var target = FindButton(targetManager, 11);
                var otherSceneSlot = FindButton(sourceManager, 11);

                Paste(sourceScene.Table, 111, targetScene.Table, 11, InternalCommandType.CutAction);

                Assert.Null(source.Tag);
                Assert.Null(source.Content);
                Assert.Null(source.ToolTip);
                Assert.Null(otherSceneSlot.Tag);
                Assert.Equal("跨场景源动作", Assert.IsType<ButtonData>(target.Tag).Title);
                Assert.Null(sourceScene.Buttons.GetButtonDataByID(111, sourceScene.Table));
                Assert.Equal("跨场景源动作", targetScene.Buttons.GetButtonDataByID(11, targetScene.Table)?.Title);
                DrainRefreshes();
            }
            finally
            {
                targetManager.Close();
                sourceManager.Close();
                DrainRefreshes();
            }
        });
    }

    [Fact]
    public void PasteWithoutOpenPanels_PublishesBothChangedScenes()
    {
        WpfTestHost.Run(() =>
        {
            using var source = new PasteScene();
            using var target = new PasteScene(pageCount: 1);
            source.Put(11, "源动作");
            var changed = new List<string>();
            AppStateManager.ActionPageChanged += changed.Add;
            try
            {
                Paste(source.Table, 11, target.Table, 11, InternalCommandType.CutAction);
                Assert.Contains(source.Table, changed);
                Assert.Contains(target.Table, changed);
            }
            finally
            {
                AppStateManager.ActionPageChanged -= changed.Add;
            }
        });
    }

    [Fact]
    public void PasteAfterSourceWasDeleted_DoesNotThrowOrCreateAnAction()
    {
        WpfTestHost.Run(() =>
        {
            using var scene = new PasteScene();
            scene.Put(11, "随后被删除的动作");
            Paste(scene.Table, 11, scene.Table, 12, InternalCommandType.CutAction,
                beforeClick: () => scene.Buttons.DeleteAction(11, scene.Table));
            Assert.Null(scene.Buttons.GetButtonDataByID(12, scene.Table));
        });
    }

    [Fact]
    public void CutPastedToItsOwnSlot_PreservesTheAction()
    {
        WpfTestHost.Run(() =>
        {
            using var scene = new PasteScene();
            scene.Put(11, "原动作");
            Paste(scene.Table, 11, scene.Table, 11, InternalCommandType.CutAction);
            Assert.Equal("原动作", scene.Buttons.GetButtonDataByID(11, scene.Table)?.Title);
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Cut_PublishesEachChangedSceneOnce_AfterAllPanelsAreCurrent(bool acrossScenes, bool showSource)
    {
        WpfTestHost.Run(() =>
        {
            using var sourceScene = new PasteScene();
            using var targetScene = acrossScenes ? new PasteScene(pageCount: 1) : null;
            string targetTable = targetScene?.Table ?? sourceScene.Table;
            sourceScene.Put(111, "待移动动作");
            var sourceManager = new ActionPageManageWindow(sourceScene.Table);
            var targetManager = acrossScenes ? new ActionPageManageWindow(targetTable) : null;
            string previousScene = AppStateManager.CommonState;
            MainWindow? main = null;
            Action<string>? onChanged = null;
            try
            {
                AppStateManager.CommonState = showSource ? sourceScene.Table : targetTable;
                main = new MainWindow();
                main.Initialize();
                var region = Assert.IsType<MainWindowViewModel>(main.DataContext).Common;
                if (showSource || !acrossScenes)
                {
                    Assert.True(region.SelectPage(1));
                    if (!showSource) Assert.True(region.SelectPage(0));
                }
                var source = FindButton(sourceManager, 111);
                var target = FindButton(targetManager ?? sourceManager, 11);
                var changed = new List<string>();
                var consistent = new List<bool>();
                bool MainIsCurrent() => showSource ? region.Slots[0].Data == null
                    : region.Slots[0].Data?.Title == "待移动动作";
                onChanged = table =>
                {
                    changed.Add(table);
                    consistent.Add(source.Tag == null && source.Content == null && source.ToolTip == null
                        && target.Tag is ButtonData { Title: "待移动动作" } && MainIsCurrent());
                };
                AppStateManager.ActionPageChanged += onChanged;

                Paste(sourceScene.Table, 111, targetTable, 11, InternalCommandType.CutAction);

                string[] expected = acrossScenes ? [sourceScene.Table, targetTable] : [sourceScene.Table];
                Assert.Equal(expected, changed);
                Assert.All(consistent, state => Assert.True(state));
                Assert.True(MainIsCurrent());
                DrainRefreshes();
                Assert.Equal(expected, changed);
                Assert.True(MainIsCurrent());
                Assert.Null(source.Tag);
                Assert.Null(source.Content);
                Assert.Null(source.ToolTip);
                Assert.Equal("待移动动作", Assert.IsType<ButtonData>(target.Tag).Title);
                if (!acrossScenes)
                {
                    Assert.True(region.SelectPage(1));
                    Assert.Null(region.Slots[0].Data);
                }
            }
            finally
            {
                if (onChanged != null) AppStateManager.ActionPageChanged -= onChanged;
                main?.Close();
                targetManager?.Close();
                sourceManager.Close();
                DrainRefreshes();
                AppStateManager.CommonState = previousScene;
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PasteWithoutChanges_DoesNotPublishNotifications(bool sourceDeleted)
    {
        WpfTestHost.Run(() =>
        {
            using var scene = new PasteScene();
            scene.Put(11, "原动作");
            var changed = new List<string>();
            AppStateManager.ActionPageChanged += changed.Add;
            try
            {
                Paste(scene.Table, 11, scene.Table, sourceDeleted ? 12 : 11, InternalCommandType.CutAction,
                    beforeClick: sourceDeleted ? () => scene.Buttons.DeleteAction(11, scene.Table) : null);
                Assert.Empty(changed);
            }
            finally
            {
                AppStateManager.ActionPageChanged -= changed.Add;
            }
        });
    }

    private static void Paste(string sourceTable, int sourceId, string targetTable, int targetId,
        InternalCommandType commandType, Action? beforeClick = null)
    {
        var menu = new CreateActionMenu(targetId, targetTable);
        try
        {
            InternalCommandManager.Instance.PublishCommand(new InternalCommand
            {
                CommandType = commandType,
                TableName = sourceTable,
                ButtonId = sourceId
            });
            var button = Assert.IsType<Button>(menu.FindName("PasteActionButton"));
            Assert.Equal(Visibility.Visible, button.Visibility);
            beforeClick?.Invoke();
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        finally
        {
            menu.Close();
            InternalCommandManager.Instance.Clear();
        }
    }

    private static Button FindButton(ActionPageManageWindow window, int id)
    {
        var list = Assert.IsType<ListView>(window.FindName("MainListView"));
        var canvas = Assert.IsType<Canvas>(list.Items[id / 100]);
        var grid = canvas.Children.OfType<UniformGrid>().Single();
        return grid.Children.OfType<Button>().Single(button => button.Name == $"Btn{id}");
    }

    private static void DrainRefreshes() => Dispatcher.CurrentDispatcher.Invoke(
        DispatcherPriority.ApplicationIdle, new Action(() => { }));

    private sealed class PasteScene : IDisposable
    {
        public string Table { get; } = "paste_" + Guid.NewGuid().ToString("N")[..8];
        public ButtonDatabase Buttons { get; }
        private readonly ActionPageDatabase _pages;

        public PasteScene(int pageCount = 2)
        {
            DatabaseHelper.EnsureDatabaseDirectoryExists();
            ConventionRepository.EnsureInitialized();
            OpenMainWindowRepository.EnsureInitialized();
            AppearanceRepository.EnsureInitialized();
            BlacklistRepository.EnsureBlacklistInitialized();
            McpSettingsRepository.EnsureInitialized();
            AppStateManager.LoadSettings();
            Buttons = new ButtonDatabase();
            _pages = new ActionPageDatabase();
            _pages.CreateAndInitTable(Table, sceneName: Table);
            using var pages = new ActionPageManager();
            for (int index = 0; index < pageCount; index++)
                Assert.Equal(ActionPageResult.Success, pages.AddPage(Table, index));
        }

        public void Put(int id, string title) => Buttons.UpdateAction(new ButtonData
        {
            ButtonID = id,
            Title = title,
            Location = "test.exe",
            Description = "动作提示",
            ActionType = ActionType.OpenFile,
            CreateTime = DateTime.Now
        }, Table);

        public void Dispose()
        {
            Buttons.DeleteButtonTable(Table);
            _pages.DeleteActionPageTable(Table);
            _pages.DeleteScene(Table);
            Buttons.Dispose();
        }
    }
}
