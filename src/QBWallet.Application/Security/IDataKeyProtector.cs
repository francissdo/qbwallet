namespace QBWallet.Application.Security;

public interface IDataKeyProtector
{
    Task<string> WrapAsync(ReadOnlyMemory<byte> dataKey, CancellationToken cancellationToken = default);
    Task<byte[]> UnwrapAsync(string wrappedDataKey, CancellationToken cancellationToken = default);
}
