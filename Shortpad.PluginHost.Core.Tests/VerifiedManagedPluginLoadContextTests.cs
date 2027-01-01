using System.Reflection;
using System.Runtime.Loader;
using Shortpad.Contracts.Plugins;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class VerifiedManagedPluginLoadContextTests
{
    private sealed class Context : VerifiedManagedPluginLoadContext
    {
        public Context() : base([Path.GetDirectoryName(typeof(object).Assembly.Location)!]) { }
        public Assembly? Resolve(AssemblyName name) => base.Load(name);
        public nint ResolveNative(string name) => base.LoadUnmanagedDll(name);
    }

    [Fact]
    public void ResolvesOnlyExactFrameworkAndContractIdentities()
    {
        var context = new Context();
        try
        {
            var contract = typeof(IPluginModule).Assembly;
            var identity = contract.GetName();
            Assert.True(context.CanResolve(identity));
            var resolved = context.Resolve(identity)!;
            Assert.Same(AssemblyLoadContext.Default, AssemblyLoadContext.GetLoadContext(resolved));
            Assert.Equal(contract.Location, resolved.Location);
            identity.Version = new Version(99, 0, 0, 0);
            Assert.False(context.CanResolve(identity));
            Assert.Throws<FileLoadException>(() => context.Resolve(identity));
            Assert.True(context.CanResolve(typeof(object).Assembly.GetName()));
        }
        finally { context.Unload(); }
    }

    [Fact]
    public void RejectsUnknownManagedAndNativeDependencies()
    {
        var context = new Context();
        try
        {
            var unknown = new AssemblyName("Unknown.Plugin.Dependency, Version=1.0.0.0");
            Assert.False(context.CanResolve(unknown));
            Assert.Throws<FileLoadException>(() => context.Resolve(unknown));
            Assert.Throws<DllNotFoundException>(() => context.ResolveNative("kernel32.dll"));
        }
        finally { context.Unload(); }
    }
}

