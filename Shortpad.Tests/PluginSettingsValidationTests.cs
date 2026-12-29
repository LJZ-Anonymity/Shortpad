using Shortpad.Contracts.Plugins;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

public class PluginSettingsValidationTests
{
    private static PluginSettingsPage Page => new("Example", [
        new("count","Count",PluginSettingKind.Integer,"10","5",Minimum:1,Maximum:20),
        new("enabled","Enabled",PluginSettingKind.Boolean,"true","false"),
        new("mode","Mode",PluginSettingKind.Choice,"a","b",Choices:["a","b"])
    ]);
    [Fact] public void ValidSchemaAndSubmission()
    {
        PluginSettingsValidation.Validate(Page);
        PluginSettingsValidation.ValidateValues(Page,new Dictionary<string,string>{{"count","20"},{"enabled","false"},{"mode","b"}});
    }
    [Theory]
    [InlineData("21","false","b")]
    [InlineData("5","False","b")]
    [InlineData("5","true","missing")]
    [InlineData("1.0","true","a")]
    public void RejectsInvalidValues(string count,string enabled,string mode) =>
        Assert.Throws<InvalidDataException>(() => PluginSettingsValidation.ValidateValues(Page,new Dictionary<string,string>{{"count",count},{"enabled",enabled},{"mode",mode}}));
    [Fact] public void RejectsMissingAndDuplicateFields()
    {
        Assert.Throws<InvalidDataException>(() => PluginSettingsValidation.ValidateValues(Page,new Dictionary<string,string>{{"count","10"}}));
        Assert.Throws<InvalidDataException>(() => PluginSettingsValidation.Validate(Page with { Fields = [Page.Fields[0],Page.Fields[0]] }));
    }
    [Fact] public void RejectsInvalidDefault() =>
        Assert.Throws<InvalidDataException>(() => PluginSettingsValidation.Validate(Page with { Fields = [Page.Fields[0] with { DefaultValue = "99" }] }));
}
