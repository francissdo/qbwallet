using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QBWallet.Infrastructure.Persistence;

public sealed class WalletDbContextFactory : IDesignTimeDbContextFactory<WalletDbContext>
{
    public WalletDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__WalletDb");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set ConnectionStrings__WalletDb before running EF Core tooling.");

        var options = new DbContextOptionsBuilder<WalletDbContext>().UseSqlServer(connectionString).Options;
        return new WalletDbContext(options);
    }
}
