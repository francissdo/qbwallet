using Microsoft.Data.SqlClient;

namespace QBWallet.DevData;

/// <summary>Refuses to touch anything that does not look like a developer's own machine.</summary>
public static class DevOnlyGuard
{
    private static readonly string[] DatabaseSuffixes = ["Dev", "Test", "Local"];

    /// <returns>Why the tool must not run, or null when it may.</returns>
    public static string? Check(IEnumerable<string?> environments, string? connectionString, string? vaultAddress)
    {
        var named = environments.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
        if (named.Count == 0 || named.Any(name => !string.Equals(name, "Development", StringComparison.OrdinalIgnoreCase)))
            return "This tool runs only when the environment is Development.";

        if (string.IsNullOrWhiteSpace(connectionString))
            return "ConnectionStrings__WalletDb is not set.";
        var sql = new SqlConnectionStringBuilder(connectionString);
        var server = sql.DataSource.Trim();
        if (server.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
            server = server[4..];
        server = server.Split('\\', ',')[0];
        string[] local = ["(localdb)", "(local)", ".", "localhost", "127.0.0.1", Environment.MachineName];
        if (!local.Contains(server, StringComparer.OrdinalIgnoreCase) || sql.FailoverPartner.Length > 0)
            return $"The database server \"{sql.DataSource}\" is not on this machine.";
        if (sql.AttachDBFilename.Length > 0
            || !DatabaseSuffixes.Any(suffix => sql.InitialCatalog.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
            return $"The database name \"{sql.InitialCatalog}\" must end in Dev, Test or Local.";

        if (!string.IsNullOrWhiteSpace(vaultAddress)
            && (!Uri.TryCreate(vaultAddress, UriKind.Absolute, out var vault) || !vault.IsLoopback))
            return $"Vault at \"{vaultAddress}\" is not on this machine.";
        return null;
    }
}
