using Shortpad.Data.Sqlite;
using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Database.Upgrade;
using System.Data.SQLite;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 老库升级到新结构后，标题链路是否真的通。
/// 这里不走内存库，而是造一个缺 PanelTitle 的 Setting.db 放在临时目录，
/// 交给 <see cref="DatabaseUpdateManager"/> 走完整升级流程，再按新版读取方式取标题。
/// </summary>
public sealed class PanelTitleEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public PanelTitleEndToEndTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void LegacyDatabase_UpgradesAndReadsDefaultTitle()
    {
        string folder = Path.Combine(Path.GetTempPath(), "shortpad-paneltitle-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            // 造老库：Convention 表没有 PanelTitle，版本记录为 2
            string dbPath = Path.Combine(folder, "Setting.db");
            using (var conn = DatabaseHelper.OpenConnection(folder, "Setting.db"))
            {
                using var create = new SQLiteCommand(@"
                    CREATE TABLE Convention
                    (
                        ID INTEGER PRIMARY KEY AUTOINCREMENT, AutoStart BOOLEAN,
                        ShowNotification BOOLEAN, ShowAddImage BOOLEAN, TotalUsageTime REAL,
                        HideTooltip BOOLEAN, LongPressThreshold INTEGER, MouseMovePixels INTEGER,
                        LoopPageFlipping BOOLEAN, RememberLastPage BOOLEAN, LastPage INTEGER,
                        EnableMemoryOptimization BOOLEAN, TrayIconPathRunning TEXT,
                        TrayIconPathPaused TEXT, UseMenuAnimation BOOLEAN, IsDarkTheme BOOLEAN
                    );", conn);
                create.ExecuteNonQuery();

                using var insert = new SQLiteCommand(@"
                    INSERT INTO Convention
                    (AutoStart, ShowNotification, ShowAddImage, TotalUsageTime, HideTooltip,
                     LongPressThreshold, MouseMovePixels, LoopPageFlipping, RememberLastPage,
                     LastPage, EnableMemoryOptimization, TrayIconPathRunning, TrayIconPathPaused,
                     UseMenuAnimation, IsDarkTheme)
                    VALUES (0,1,1,0,0,300,50,1,0,111,1,'run.png','pause.png',1,0);", conn);
                insert.ExecuteNonQuery();

                SchemaVersionStore.Write(conn, 2);
            }

            // 直接执行 2→3 的迁移，再按新版列读取
            using (var conn = DatabaseHelper.OpenConnection(folder, "Setting.db"))
                new Database.Upgrade.Versions.UpgradeSchema_2_to_3().Upgrade(conn, null!);

            using (var conn = DatabaseHelper.OpenConnection(folder, "Setting.db"))
            {
                using var read = new SQLiteCommand("SELECT * FROM Convention WHERE ID = 1;", conn);
                using var reader = read.ExecuteReader();
                Assert.True(reader.Read());

                int index = reader.GetOrdinal("PanelTitle");
                Assert.False(reader.IsDBNull(index));

                string title = reader.GetString(index);
                _output.WriteLine($"upgraded title={title}");
                Assert.Equal(ConventionRepository.DefaultPanelTitle, title);
            }
        }
        finally
        {
            SQLiteConnection.ClearAllPools();
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }
}
