using System.Data.SQLite;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Services.Mcp;
using Shortpad.Views.Settings.Integration.Mcp;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class McpConsentWindowTests
{
    [Fact]
    public void SettingsPage_ListsAndPersistsIndividualConsent_InTemporaryDatabase()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var db = new ButtonDatabase();
        string table = "consentui_" + Guid.NewGuid().ToString("N");
        string uid = Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            using (var connection = db.OpenConnection())
            using (var cmd = new SQLiteCommand($"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, ActionUid) VALUES (1, 'UI test', 'OpenWebsite', @uid)", connection))
            {
                cmd.Parameters.AddWithValue("@uid", uid);
                cmd.ExecuteNonQuery();
            }
            WpfTestHost.Run(() =>
            {
                McpPolicyRepository.Initialize([]);
                McpRuntimeState.SetPolicy(McpPolicyRepository.ReadExclusions());
                McpPolicyRepository.SetExcluded(uid, true);
                McpRuntimeState.SetPolicy(McpPolicyRepository.ReadExclusions());
                var control = new McpControl();
                var window = new Window { Content = control, ShowActivated = false, ShowInTaskbar = false, Opacity = 0, Width = 700, Height = 600 };
                window.Show();
                try
                {
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var vm = Assert.IsType<McpViewModel>(control.DataContext);
                    var expander = Assert.IsType<System.Windows.Controls.Expander>(control.FindName("ConsentExpander"));
                    expander.IsExpanded = true;
                    window.UpdateLayout();
                    var item = Assert.Single(vm.ActionConsents.Where(x => x.Uid == uid));
                    var list = Assert.IsType<System.Windows.Controls.ListBox>(control.FindName("ActionConsentList"));
                    Assert.Contains(item, list.Items.Cast<McpConsentItem>());
                    Assert.False(item.Granted);
                    Assert.True(vm.SetActionConsent(item, true));
                    Assert.False(McpPolicyRepository.ReadExclusions().Contains(uid));
                    var granted = Assert.Single(vm.ActionConsents.Where(x => x.Uid == uid));
                    Assert.True(granted.Granted);
                    Assert.True(vm.SetActionConsent(granted, false));
                    Assert.True(McpPolicyRepository.ReadExclusions().Contains(uid));
                }
                finally { window.Close(); }
            });
        }
        finally
        {
            McpConsentRepository.Set(uid, null);
            McpPolicyRepository.SetExcluded(uid, false);
            McpRuntimeState.Revoke(uid);
            db.DeleteButtonTable(table);
        }
    }
}
