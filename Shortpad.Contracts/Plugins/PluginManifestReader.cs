using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Shortpad.Contracts.Constants;

namespace Shortpad.Contracts.Plugins;

public sealed record PluginManifest(string Id, string Name, string Version, string Author,
    string Description, int MinHostApiVersion);

/// <summary>Reads the optional assembly attribute without loading the plugin assembly.</summary>
public static class PluginManifestReader
{
    public static PluginManifest? Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length <= 0 || file.Length > 64 * 1024 * 1024)
            throw new InvalidDataException("插件大小超出限制。");
        using var pe = new PEReader(file);
        if (!pe.HasMetadata) throw new BadImageFormatException("缺少托管元数据。");
        var reader = pe.GetMetadataReader();
        if (!reader.IsAssembly) throw new BadImageFormatException("不是程序集。");
        PluginManifest? manifest = null;
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var ctor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (ctor.Parent.Kind != HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)ctor.Parent);
            if (reader.GetString(type.Namespace) != "Shortpad.Contracts.Plugins" ||
                reader.GetString(type.Name) != nameof(PluginManifestAttribute) ||
                type.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
            var assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
            if (reader.GetString(assembly.Name) != "Shortpad.Contracts") continue;
            if (manifest is not null) throw new InvalidDataException("插件清单重复。");
            var blob = reader.GetBlobReader(attribute.Value);
            if (blob.ReadUInt16() != 1) throw new InvalidDataException("插件清单格式无效。");
            string? id = blob.ReadSerializedString();
            string? name = blob.ReadSerializedString();
            string? version = blob.ReadSerializedString();
            string? author = blob.ReadSerializedString();
            string? description = blob.ReadSerializedString();
            int minApi = blob.ReadInt32();
            if (!HostProtocol.IsValidPluginId(id) || string.IsNullOrWhiteSpace(name) ||
                !System.Version.TryParse(version, out _) || author is null || description is null ||
                minApi < 1 || blob.ReadUInt16() != 0 || blob.RemainingBytes != 0)
                throw new InvalidDataException("插件清单内容无效。");
            manifest = new(id!, name, version!, author, description, minApi);
        }
        return manifest;
    }
}
