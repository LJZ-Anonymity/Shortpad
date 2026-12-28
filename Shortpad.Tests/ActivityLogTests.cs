using Shortpad.Contracts.Models;
using Shortpad.Helpers.Common;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

[Collection(SharedDatabaseCollection.Name)]
public sealed class ActivityLogTests
{
    [Fact]
    public void TriggerRecordsIdentityWithoutActionParameters()
    {
        string uid = Guid.NewGuid().ToString("N");
        string secret = "private-" + Guid.NewGuid().ToString("N");
        ActivityLog.ActionTriggered(new ButtonData
        {
            ActionUid = uid, Title = "测试\n动作", ActionType = ActionType.ExecuteCommand,
            Location = secret, Data1 = secret, Data2 = secret, Data3 = secret
        });
        string text = File.ReadAllText(AppLog.CurrentFilePath);
        Assert.Contains("测试 动作，类型 ExecuteCommand，ID " + uid, text);
        Assert.DoesNotContain(secret, text);
    }
}
