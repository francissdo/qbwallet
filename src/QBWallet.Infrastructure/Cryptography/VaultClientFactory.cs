using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using VaultSharp;
using VaultSharp.V1.AuthMethods.Token;

namespace QBWallet.Infrastructure.Cryptography;

public static class VaultClientFactory
{
    public static void ValidateAddress(IConfiguration configuration, IHostEnvironment environment)
    {
        var address = configuration["Vault:Address"];
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("Vault:Address must be an absolute URL without credentials, query, or fragment.");

        if (uri.Scheme == Uri.UriSchemeHttps)
            return;

        if (uri.Scheme == Uri.UriSchemeHttp
            && environment.IsDevelopment()
            && configuration.GetValue<bool>("Vault:AllowInsecureLoopback")
            && IPAddress.TryParse(uri.Host, out var ip)
            && IPAddress.IsLoopback(ip))
            return;

        throw new InvalidOperationException(
            "Vault:Address must use HTTPS. HTTP is allowed only for a loopback IP in Development with Vault:AllowInsecureLoopback enabled.");
    }

    public static IVaultClient Create(IConfiguration configuration, IHostEnvironment environment, TimeSpan? timeout = null)
    {
        ValidateAddress(configuration, environment);
        var token = configuration["Vault:Token"];
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Required configuration 'Vault:Token' is missing.");

        var settings = new VaultClientSettings(configuration["Vault:Address"]!, new TokenAuthMethodInfo(token))
        {
            PostProcessHttpClientHandlerAction = handler =>
            {
                if (handler is HttpClientHandler clientHandler)
                    clientHandler.AllowAutoRedirect = false;
                else if (handler is SocketsHttpHandler socketsHandler)
                    socketsHandler.AllowAutoRedirect = false;
                else
                    throw new InvalidOperationException("Vault's HTTP handler does not support redirect protection.");
            }
        };
        if (timeout is not null)
            settings.VaultServiceTimeout = timeout;
        return new VaultClient(settings);
    }
}
