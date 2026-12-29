using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Identity;

namespace QBWallet.Infrastructure.Persistence;

public sealed class WalletDbContext(DbContextOptions<WalletDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<CryptoWallet> CryptoWallets => Set<CryptoWallet>();
    public DbSet<TransactionRecord> TransactionRecords => Set<TransactionRecord>();
    public DbSet<MarketplaceStore> MarketplaceStores => Set<MarketplaceStore>();
    public DbSet<MarketplaceProduct> MarketplaceProducts => Set<MarketplaceProduct>();
    public DbSet<MarketplaceAttachment> MarketplaceAttachments => Set<MarketplaceAttachment>();
    public DbSet<MarketplaceOrder> MarketplaceOrders => Set<MarketplaceOrder>();
    public DbSet<CommissionRate> CommissionRates => Set<CommissionRate>();
    public DbSet<Lottery> Lotteries => Set<Lottery>();
    public DbSet<LotteryTicket> LotteryTickets => Set<LotteryTicket>();
    public DbSet<PracticeAccount> PracticeAccounts => Set<PracticeAccount>();
    public DbSet<LotterySettings> LotterySettings => Set<LotterySettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<CryptoWallet>(entity =>
        {
            entity.HasIndex(wallet => new { wallet.UserId, wallet.Network, wallet.PublicAddress }).IsUnique();
            entity.Property(wallet => wallet.PublicAddress).HasMaxLength(128).IsRequired();
            entity.Property(wallet => wallet.Network).HasMaxLength(32).IsRequired();
            entity.Property(wallet => wallet.EncryptedSeed).IsRequired();
            entity.Property(wallet => wallet.Nonce).HasMaxLength(12).IsRequired();
            entity.Property(wallet => wallet.AuthenticationTag).HasMaxLength(16).IsRequired();
            entity.Property(wallet => wallet.WrappedDataKey).HasMaxLength(4096).IsRequired();
            entity.Property(wallet => wallet.AlgorithmId).HasMaxLength(64).IsRequired();
            entity.Property(wallet => wallet.KeyVersion).IsRequired();
            entity.Property(wallet => wallet.RowVersion).IsRowVersion();
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(wallet => wallet.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TransactionRecord>(entity =>
        {
            entity.HasIndex(record => new { record.CryptoWalletId, record.TransactionId }).IsUnique();
            entity.HasIndex(record => record.CreatedAtUtc);
            entity.Property(record => record.TransactionId).HasMaxLength(128).IsRequired();
            entity.Property(record => record.Direction).HasMaxLength(16).IsRequired();
            entity.Property(record => record.Status).HasMaxLength(32).IsRequired();
            entity.HasOne(record => record.Wallet)
                .WithMany(wallet => wallet.Transactions)
                .HasForeignKey(record => record.CryptoWalletId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MarketplaceStore>(entity =>
        {
            entity.HasIndex(store => store.OwnerId).IsUnique();
            entity.Property(store => store.Name).HasMaxLength(100).IsRequired();
            entity.Property(store => store.Description).HasMaxLength(2000).IsRequired();
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(store => store.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MarketplaceProduct>(entity =>
        {
            entity.HasIndex(product => product.StoreId);
            entity.Property(product => product.Name).HasMaxLength(120).IsRequired();
            entity.Property(product => product.Description).HasMaxLength(4000).IsRequired();
            entity.Property(product => product.Revision).IsConcurrencyToken();
            entity.HasOne(product => product.Store).WithMany(store => store.Products)
                .HasForeignKey(product => product.StoreId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MarketplaceAttachment>(entity =>
        {
            entity.HasKey(attachment => attachment.ProductId);
            entity.Property(attachment => attachment.FileName).HasMaxLength(120).IsRequired();
            entity.Property(attachment => attachment.Content).IsRequired();
            entity.HasOne(attachment => attachment.Product).WithOne(product => product.Attachment)
                .HasForeignKey<MarketplaceAttachment>(attachment => attachment.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Orders are business records, so they have no cascading link to users, stores or products.
        builder.Entity<MarketplaceOrder>(entity =>
        {
            entity.HasIndex(order => new { order.BuyerId, order.RequestId, order.StoreId }).IsUnique();
            entity.HasIndex(order => order.SellerId);
            entity.Property(order => order.StoreName).HasMaxLength(100).IsRequired();
            entity.Property(order => order.Status).IsConcurrencyToken();
            entity.HasMany(order => order.Lines).WithOne()
                .HasForeignKey(line => line.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MarketplaceOrderLine>(entity =>
        {
            entity.Property(line => line.Id).ValueGeneratedNever();
            entity.Property(line => line.ProductName).HasMaxLength(120).IsRequired();
        });

        builder.Entity<CommissionRate>(entity =>
        {
            entity.HasKey(rate => rate.Feature);
            entity.Property(rate => rate.Feature).HasMaxLength(64);
            entity.ToTable(table => table.HasCheckConstraint("CK_CommissionRates_Range",
                "[RateBasisPoints] BETWEEN 0 AND 10000 AND [FlatFee] >= 0"));
            entity.HasData(
                new CommissionRate { Feature = CommissionRate.MarketplaceSale, RateBasisPoints = CommissionRate.DefaultBasisPoints },
                new CommissionRate { Feature = CommissionRate.LotteryWinnings, RateBasisPoints = CommissionRate.DefaultBasisPoints });
        });

        builder.Entity<LotterySettings>(entity =>
        {
            entity.Property(settings => settings.Id).ValueGeneratedNever();
            entity.ToTable(table => table.HasCheckConstraint("CK_LotterySettings_Range",
                "[Id] = 1 AND [MaxPool] BETWEEN 2 AND 1000000000 AND [StartingCredits] >= 0 AND [ExpiryDays] >= 1"));
            entity.HasData(new LotterySettings());
        });

        // Like orders, lottery records are kept when a user is removed.
        builder.Entity<Lottery>(entity =>
        {
            entity.Ignore(lottery => lottery.Pool);
            entity.HasIndex(lottery => new { lottery.Status, lottery.CreatedAtUtc });
            entity.Property(lottery => lottery.Title).HasMaxLength(80).IsRequired();
            entity.Property(lottery => lottery.Seed).HasMaxLength(64).IsRequired();
            entity.Property(lottery => lottery.SeedHash).HasMaxLength(64).IsRequired();
            entity.Property(lottery => lottery.Revision).IsConcurrencyToken();
            entity.HasMany(lottery => lottery.Tickets).WithOne()
                .HasForeignKey(ticket => ticket.LotteryId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LotteryTicket>(entity =>
        {
            entity.Property(ticket => ticket.Id).ValueGeneratedNever();
            entity.HasIndex(ticket => new { ticket.LotteryId, ticket.Number }).IsUnique();
            entity.HasIndex(ticket => ticket.BuyerId);
            entity.Property(ticket => ticket.DisclaimerVersion).HasMaxLength(32).IsRequired();
        });

        builder.Entity<PracticeAccount>(entity =>
        {
            entity.HasKey(account => account.UserId);
            entity.Property(account => account.UserId).ValueGeneratedNever();
            entity.Property(account => account.Revision).IsConcurrencyToken();
            entity.ToTable(table => table.HasCheckConstraint("CK_PracticeAccounts_Balance", "[Balance] >= 0"));
        });
    }

    public override int SaveChanges()
    {
        UpdateAuditTimestamps();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UpdateAuditTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void UpdateAuditTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.CreatedAtUtc = now;
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Entity.UpdatedAtUtc = now;
        }
    }
}
