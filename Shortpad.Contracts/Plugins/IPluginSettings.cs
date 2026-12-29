using System.IO;

namespace Shortpad.Contracts.Plugins;

/// <summary>Optional declarative settings. Implementations must not activate the default action.
/// SaveAsync must validate and persist atomically or throw without changing saved settings.</summary>
public interface IPluginSettings
{
    PluginSettingsPage GetSettings();
    Task SaveSettingsAsync(IReadOnlyDictionary<string, string> values);
}

public enum PluginSettingKind { Text, Boolean, Integer, Choice }
public sealed record PluginSettingField(string Id, string Label, PluginSettingKind Kind, string Value,
    string DefaultValue, string? Description = null, int? Minimum = null, int? Maximum = null,
    IReadOnlyList<string>? Choices = null);
public sealed record PluginSettingsPage(string Title, IReadOnlyList<PluginSettingField> Fields);

public static class PluginSettingsValidation
{
    public static PluginSettingsPage Validate(PluginSettingsPage? page)
    {
        if (page is null || string.IsNullOrWhiteSpace(page.Title) || page.Title.Length > 128 ||
            page.Fields is null || page.Fields.Count > 32)
            throw new InvalidDataException("Invalid plugin settings schema.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in page.Fields)
        {
            if (field is null || string.IsNullOrWhiteSpace(field.Id) || field.Id.Length > 64 ||
                !ids.Add(field.Id) || string.IsNullOrWhiteSpace(field.Label) || field.Label.Length > 128 ||
                (field.Description?.Length ?? 0) > 512 || !Enum.IsDefined(field.Kind) ||
                (field.Minimum.HasValue && field.Maximum.HasValue && field.Minimum > field.Maximum) ||
                (field.Kind != PluginSettingKind.Integer && (field.Minimum.HasValue || field.Maximum.HasValue)) ||
                (field.Kind != PluginSettingKind.Choice && field.Choices is not null) ||
                (field.Kind == PluginSettingKind.Choice && (field.Choices is null || field.Choices.Count is < 1 or > 32 ||
                    field.Choices.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 128) ||
                    field.Choices.Distinct(StringComparer.Ordinal).Count() != field.Choices.Count)) ||
                !ValidValue(field, field.Value) || !ValidValue(field, field.DefaultValue))
                throw new InvalidDataException("Invalid plugin settings field.");
        }
        return page;
    }

    public static void ValidateValues(PluginSettingsPage page, IReadOnlyDictionary<string,string>? values)
    {
        Validate(page);
        if (values is null || values.Count != page.Fields.Count ||
            page.Fields.Any(f => !values.TryGetValue(f.Id, out var value) || !ValidValue(f, value)))
            throw new InvalidDataException("Invalid plugin settings values.");
    }

    private static bool ValidValue(PluginSettingField f, string? value) =>
        value is not null && value.Length <= 1024 && (f.Kind switch
        {
            PluginSettingKind.Text => true,
            PluginSettingKind.Boolean => value is "true" or "false",
            PluginSettingKind.Integer => int.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out int number) &&
                (!f.Minimum.HasValue || number >= f.Minimum) && (!f.Maximum.HasValue || number <= f.Maximum),
            PluginSettingKind.Choice => f.Choices?.Contains(value, StringComparer.Ordinal) == true,
            _ => false
        });
}
