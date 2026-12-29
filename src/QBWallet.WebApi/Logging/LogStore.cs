using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Logging;

public interface ILogStore
{
    /// <param name="replay">The entries may already be stored, so skip those.</param>
    Task WriteAsync(IReadOnlyCollection<LogEntry> entries, bool replay, CancellationToken cancellationToken);
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
    Task<string[]> AdministratorEmailsAsync(CancellationToken cancellationToken);
    Task PurgeAsync(DateTimeOffset olderThan, CancellationToken cancellationToken);
}

public sealed class DatabaseLogStore(IServiceScopeFactory scopes) : ILogStore
{
    public Task WriteAsync(IReadOnlyCollection<LogEntry> entries, bool replay, CancellationToken cancellationToken) =>
        UseAsync(async db =>
        {
            IEnumerable<LogEntry> missing = entries;
            if (replay)
            {
                var ids = entries.Select(entry => entry.Id).ToList();
                var stored = await db.LogEntries.Where(entry => ids.Contains(entry.Id)).Select(entry => entry.Id)
                    .ToListAsync(cancellationToken);
                missing = entries.ExceptBy(stored, entry => entry.Id);
            }
            db.LogEntries.AddRange(missing);
            return await db.SaveChangesAsync(cancellationToken);
        });

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            // Querying the table also catches a reachable server with a missing or unusable database.
            await UseAsync(db => db.LogEntries.AsNoTracking().Select(entry => entry.Id).Take(1).ToListAsync(timeout.Token));
            return true;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public Task<string[]> AdministratorEmailsAsync(CancellationToken cancellationToken) =>
        UseAsync(db => db.Users
            .Where(user => !user.IsSuspended && user.Email != null
                && db.UserRoles.Any(link => link.UserId == user.Id
                    && db.Roles.Any(role => role.Id == link.RoleId && role.Name == AdminAuditEntry.AdminRole)))
            .Select(user => user.Email!)
            .ToArrayAsync(cancellationToken));

    public Task PurgeAsync(DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        UseAsync(async db => db.Database.IsRelational()
            ? await db.LogEntries.Where(entry => entry.AtUtc < olderThan).ExecuteDeleteAsync(cancellationToken)
            : 0);

    private Task<T> UseAsync<T>(Func<WalletDbContext, Task<T>> action) => LogSuppression.RunAsync(async () =>
    {
        using var scope = scopes.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<WalletDbContext>());
    });
}
