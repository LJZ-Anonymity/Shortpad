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
    private VerifiedPluginImage(byte[] bytes) => this.bytes = bytes;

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
        if (!reader.IsAssembly || reader.GetTableRowCount(TableIndex.File) != 0 ||
            reader.GetTableRowCount(TableIndex.ModuleRef) != 0)
            throw new InvalidDataException("插件包含外部模块或本机依赖。");
        foreach (var handle in reader.MethodDefinitions)
            if ((reader.GetMethodDefinition(handle).Attributes & MethodAttributes.PinvokeImpl) != 0)
                throw new InvalidDataException("插件包含本机调用。");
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
        return new VerifiedPluginImage(image);
    }
}
