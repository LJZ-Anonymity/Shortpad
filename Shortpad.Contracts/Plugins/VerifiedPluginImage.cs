using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Shortpad.Contracts.Plugins;

/// <summary>Reads one managed image, verifies its content and rejects external module dependencies.</summary>
public sealed class VerifiedPluginImage
{
    private readonly byte[] bytes;
    public string? PluginId { get; }
    private VerifiedPluginImage(byte[] bytes, string? pluginId) { this.bytes = bytes; PluginId = pluginId; }

    public Stream OpenRead() => new MemoryStream(bytes, writable: false);

    public static VerifiedPluginImage Read(string path, string expectedSha256, Func<AssemblyName, bool> isTrustedReference)
    {
        if (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("无效的插件指纹。");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length <= 0 || file.Length > 64 * 1024 * 1024)
            throw new InvalidDataException("插件大小超出限制。");
        byte[] image = new byte[checked((int)file.Length)];
        file.ReadExactly(image);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(image), Convert.FromHexString(expectedSha256)))
            throw new InvalidDataException("插件内容已变更。");
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata || pe.PEHeaders.CorHeader is not { } cor ||
            (cor.Flags & CorFlags.ILOnly) == 0 || (cor.Flags & CorFlags.NativeEntryPoint) != 0)
            throw new InvalidDataException("仅支持纯托管插件。");
        var reader = pe.GetMetadataReader();
        if (!reader.IsAssembly || reader.GetTableRowCount(TableIndex.File) != 0)
            throw new InvalidDataException("插件包含外部模块或本机依赖。");
        for (int i = 1; i <= reader.GetTableRowCount(TableIndex.ModuleRef); i++)
        {
            string library = reader.GetString(reader.GetModuleReference(MetadataTokens.ModuleReferenceHandle(i)).Name);
            if (!PluginSystemImports.IsSystemLibrary(library))
                throw new InvalidDataException("插件包含未允许的本机库。");
        }
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if ((method.Attributes & MethodAttributes.PinvokeImpl) == 0) continue;
            var import = method.GetImport();
            if (import.Module.IsNil || !PluginSystemImports.IsAllowed(
                reader.GetString(reader.GetModuleReference(import.Module).Name), reader.GetString(import.Name)))
                throw new InvalidDataException("插件包含未允许的本机调用。");
        }
        foreach (var handle in reader.AssemblyReferences)
        {
            var reference = reader.GetAssemblyReference(handle);
            var name = new AssemblyName { Name = reader.GetString(reference.Name), Version = reference.Version };
            name.CultureName = reference.Culture.IsNil ? "" : reader.GetString(reference.Culture);
            var key = reader.GetBlobBytes(reference.PublicKeyOrToken);
            if ((reference.Flags & AssemblyFlags.PublicKey) != 0) name.SetPublicKey(key);
            else name.SetPublicKeyToken(key);
            if (!isTrustedReference(name)) throw new InvalidDataException($"插件依赖未受信任：{name.Name}");
        }
        return new VerifiedPluginImage(image, ReadConstantPluginId(pe, reader));
    }

    // Read only a literal Id getter on the implementing type. No plugin code is executed.
    private static string? ReadConstantPluginId(PEReader pe, MetadataReader reader)
    {
        var ids = new List<string>();
        foreach (var typeHandle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(typeHandle);
            bool implements = type.GetInterfaceImplementations().Any(h =>
            {
                var iface = reader.GetInterfaceImplementation(h).Interface;
                if (iface.Kind != HandleKind.TypeReference) return false;
                var reference = reader.GetTypeReference((TypeReferenceHandle)iface);
                return reader.GetString(reference.Namespace) == "Shortpad.Contracts.Plugins" &&
                    reader.GetString(reference.Name) == "IPluginModule";
            });
            if (!implements) continue;
            foreach (var propertyHandle in type.GetProperties())
            {
                var property = reader.GetPropertyDefinition(propertyHandle);
                if (reader.GetString(property.Name) != "Id") continue;
                var getter = property.GetAccessors().Getter;
                if (getter.IsNil) return null;
                var method = reader.GetMethodDefinition(getter);
                if (method.RelativeVirtualAddress == 0) return null;
                var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes();
                if (il is null || il.Length != 6 || il[0] != 0x72 || il[5] != 0x2a) return null;
                int token = BitConverter.ToInt32(il, 1);
                if ((token & unchecked((int)0xff000000)) != 0x70000000) return null;
                ids.Add(reader.GetUserString(MetadataTokens.UserStringHandle(token & 0x00ffffff)));
            }
        }
        return ids.Count == 1 ? ids[0] : null;
    }
}
