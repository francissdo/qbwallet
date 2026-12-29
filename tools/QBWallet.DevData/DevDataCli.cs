using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Logging;
using QBWallet.WebApi.Security;

namespace QBWallet.DevData;

public static class DevDataCli
{
    private const string Usage = """
        Local development data. Usage: devdata <command>
          status                       Show how many rows each table holds.
          mock   [--users N]           Add mock data to a database that has none (default 25 users).
          reset  [--yes]               Delete ALL data and rebuild the database with seed data only.
          reload [--users N] [--yes]   reset, then mock.
          login  <email> [--no-browser]   Sign in to the running app as a mock user.
        Add --seed N to mock or reload to vary the generated data.
        """;

    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help")
        {
            Console.WriteLine(Usage);
            return 0;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Issuer"] = "QBWallet",
                ["Authentication:Jwt:Audience"] = "QBWallet.Web",
                ["Frontend:Origin"] = "http://localhost:5173"
            })
            .AddEnvironmentVariables()
            .Build();
        var connectionString = configuration["ConnectionStrings:WalletDb"];
        var refusal = DevOnlyGuard.Check(
            [Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")],
            connectionString, configuration["Vault:Address"]);
        if (refusal is not null)
        {
            Console.Error.WriteLine($"Refused: {refusal}");
            return 1;
        }

        await using var services = BuildServices(configuration, connectionString!);
        try
        {
            switch (args[0])
            {
                case "status":
                    await StatusAsync(services);
                    return 0;
                case "mock":
                    await MockAsync(services, configuration, args);
                    return 0;
                case "reset":
                    return await ResetAsync(services, configuration, args) ? 0 : 1;
                case "reload":
                    // Checked first so that a missing setting does not leave the database empty.
                    RequireVault(configuration);
                    Users(args);
                    Number(args, "--seed", 1);
                    if (!await ResetAsync(services, configuration, args))
                        return 1;
                    await MockAsync(services, configuration, args);
                    return 0;
                case "login" when args.Length > 1:
                    return await LoginAsync(services, configuration, args);
                default:
                    Console.Error.WriteLine(Usage);
                    return 1;
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Failed: {exception.Message}");
            return 1;
        }
    }

    private static ServiceProvider BuildServices(IConfiguration configuration, string connectionString)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Development });
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<WalletDbContext>(options => options.UseSqlServer(connectionString));
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<WalletDbContext>()
            .AddDefaultTokenProviders();
        services.AddSingleton<IDataKeyProtector, VaultTransitKeyProtector>();
        services.AddSingleton<ICryptoProvider, AesGcmCryptoProvider>();
        services.AddSingleton<ICryptoProviderFactory, CryptoProviderFactory>();
        return services.BuildServiceProvider();
    }

    private static async Task MockAsync(IServiceProvider services, IConfiguration configuration, string[] args)
    {
        var users = Users(args);
        RequireVault(configuration);
        await using (var scope = services.CreateAsyncScope())
            await Db(scope).Database.MigrateAsync();
        Console.WriteLine("Creating mock data...");
        await new MockData(services, Number(args, "--seed", 1)).GenerateAsync(users, Console.Out);
    }

    private static async Task<bool> ResetAsync(IServiceProvider services, IConfiguration configuration, string[] args)
    {
        var spool = configuration["Logging:Spool:Directory"]
            ?? throw new InvalidOperationException("Logging__Spool__Directory is not set. Use devdata.bat.");
        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);
        var name = db.Database.GetDbConnection().Database;

        if (!args.Contains("--yes"))
        {
            Console.Write($"This deletes everything in {name}, including every account. Type the database name to continue: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), name, StringComparison.Ordinal))
            {
                Console.WriteLine("Nothing was changed.");
                return false;
            }
        }

        // Unsent log entries would otherwise be replayed into the new database.
        foreach (var file in new LogSpool(spool).Files())
            file.Delete();
        if (configuration["Vault:Address"] is not null)
        {
            var vault = VaultClientFactory.Create(configuration, services.GetRequiredService<IHostEnvironment>());
            await vault.V1.Secrets.KeyValue.V2.DeleteMetadataAsync(
                (configuration["Vault:ConfigPath"] ?? "qbwallet") + "/logging",
                configuration["Vault:KvMountPoint"] ?? "secret");
        }
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        Console.WriteLine($"{name} was rebuilt with seed data only.");
        return true;
    }

    private static async Task StatusAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);
        (string Name, IQueryable<object> Rows)[] tables =
        [
            ("Users", db.Users), ("Wallets", db.CryptoWallets), ("Transactions", db.TransactionRecords),
            ("Stores", db.MarketplaceStores), ("Products", db.MarketplaceProducts), ("Orders", db.MarketplaceOrders),
            ("Lotteries", db.Lotteries), ("Lottery tickets", db.LotteryTickets), ("Practice accounts", db.PracticeAccounts),
            ("Audit entries", db.AdminAuditEntries), ("Log entries", db.LogEntries),
            ("Roles (seed)", db.Roles), ("App settings (seed)", db.AppSettings),
            ("Lottery limits (seed)", db.LotterySettings), ("Commissions (seed)", db.CommissionRates)
        ];
        foreach (var (name, rows) in tables)
            Console.WriteLine($"{name,-24}{await rows.CountAsync(),8}");
    }

    private static async Task<int> LoginAsync(IServiceProvider services, IConfiguration configuration, string[] args)
    {
        var email = args[1];
        if (!email.EndsWith(MockData.EmailDomain, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Only mock accounts ({MockData.EmailDomain}) can be signed in this way.");
            return 1;
        }
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await manager.FindByEmailAsync(email);
        if (user is null)
        {
            Console.Error.WriteLine("No such mock account. Run \"devdata mock\" first.");
            return 1;
        }
        if (string.IsNullOrWhiteSpace(configuration["Authentication:Jwt:SigningKey"]))
            throw new InvalidOperationException("Authentication__Jwt__SigningKey is not set. Use devdata.bat.");

        var token = new JwtTokenIssuer(configuration).Issue(user, "oauth", mfaPending: true).Token;
        var url = $"{configuration["Frontend:Origin"]!.TrimEnd('/')}/auth/callback#pending={Uri.EscapeDataString(token)}";
        Console.WriteLine($"Open within 5 minutes (the app must be running):\n{url}\n");
        if (!args.Contains("--no-browser"))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        if (await manager.GetTwoFactorEnabledAsync(user))
        {
            var key = await manager.GetAuthenticatorKeyAsync(user);
            var left = 30 - DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 30;
            Console.WriteLine($"Authenticator code: {Totp.Code(key!, DateTimeOffset.UtcNow)} (changes in {left} s; the previous code still works briefly)");
        }
        else
        {
            Console.WriteLine("This account has no authenticator yet: the app will show the setup key, as for a new user.");
        }
        return 0;
    }

    private static WalletDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<WalletDbContext>();

    private static void RequireVault(IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration["Vault:Address"]) || string.IsNullOrWhiteSpace(configuration["Vault:Token"]))
            throw new InvalidOperationException("Mock wallets are encrypted with Vault, which is not configured. Use devdata.bat.");
    }

    private static int Users(string[] args)
    {
        var users = Number(args, "--users", 25);
        return users is >= MockData.MinUsers and <= MockData.MaxUsers
            ? users
            : throw new ArgumentException($"--users must be {MockData.MinUsers} to {MockData.MaxUsers}.");
    }

    private static int Number(string[] args, string option, int fallback)
    {
        var index = Array.IndexOf(args, option);
        if (index < 0)
            return fallback;
        return index + 1 < args.Length && int.TryParse(args[index + 1], out var value)
            ? value
            : throw new ArgumentException($"{option} needs a whole number.");
    }
}
