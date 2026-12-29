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
