using Microsoft.AspNetCore.Identity;

namespace QBWallet.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public bool IsSuspended { get; set; }
}
