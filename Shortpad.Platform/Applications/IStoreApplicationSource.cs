namespace Shortpad.Platform.Applications;

public sealed record StoreApplication(string Name, string Id, Func<Task<Stream?>> OpenLogoAsync);

public interface IStoreApplicationSource
{
    Task<IReadOnlyList<StoreApplication>> ReadAsync(CancellationToken token);
}
