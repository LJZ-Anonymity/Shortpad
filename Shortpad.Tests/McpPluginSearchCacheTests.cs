using System.IO;
using Shortpad.Contracts.Models;
using Shortpad.Services.Mcp;
using Xunit;

namespace Shortpad.Tests;

public sealed class McpPluginSearchCacheTests
{
    [Fact]
    public void SearchCacheChecksAvailabilityAndFileChanges()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dll");
        bool enabled = true;
        int reads = 0;
        try
        {
            File.WriteAllBytes(path, [1]);
            var data = new ButtonData { ActionType = ActionType.LoadPlugin, Location = path };
            var cache = new McpPluginSearchCache(_ => new(path, "test.plugin", (++reads).ToString()), _ => enabled);
            Assert.Equal("1", cache.Get(data)?.Hash);
            Assert.Equal("1", cache.Get(data)?.Hash);
            File.WriteAllBytes(path, [1, 2]);
            Assert.Equal("2", cache.Get(data)?.Hash);
            enabled = false;
            Assert.Null(cache.Get(data));
            Assert.Equal(2, reads);
        }
        finally { File.Delete(path); }
    }
}
