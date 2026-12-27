using System.Reflection;
using System.Windows.Threading;
using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Shortpad.Models.Settings;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(SharedDatabaseCollection.Name)]
public sealed class MainWindowDeferredRefreshTests
{
    private sealed class Source : IMainWindowDataSource
    {
        public bool TableExists(string table) => true;
        public int GetPageCount(string table) => 1;
        public string? GetPageTitle(string table, int pageIndex) => null;
        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex) => new Dictionary<int, ButtonData>();
        public ButtonData? GetButton(string table, int buttonId) => null;
        public bool ShouldReturnToFirstPage(string table) => false;
        public Appearance? GetAppearance(bool isDarkMode) => null;
        public Convention? GetConventions() => null;
    }

    [Fact]
    public void HiddenPanelDefersDirtyStateUntilRefreshOnShow()
    {
        WpfTestHost.Run(() =>
        {
            var window = new MainWindow();
            bool oldLocked = AppStateManager.Locked;
            try
            {
                var vm = new MainWindowViewModel(new Source(), false, false, false);
                vm.Global.OpenScene(vm.Global.Table);
                vm.Common.OpenScene(vm.Common.Table);
                window.DataContext = vm;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(MainWindow).GetField("isInitialized", flags)!.SetValue(window, true);
                AppStateManager.Locked = true;
                typeof(MainWindow).GetMethod("OnLockStateChanged", flags)!.Invoke(window, null);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.False(vm.IsLocked);
                typeof(MainWindow).GetMethod("RefreshOnShow", flags)!.Invoke(window, [vm.Common.Table]);
                Assert.True(vm.IsLocked);
            }
            finally { AppStateManager.Locked = oldLocked; window.Close(); }
        });
    }
}
