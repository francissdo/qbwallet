namespace QBWallet.Application.Security;

public interface ICryptoProviderFactory
{
    ICryptoProvider GetRequired(string algorithmId);
}
