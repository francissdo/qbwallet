using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using QBWallet.Infrastructure.Identity;

namespace QBWallet.WebApi.Security;

public sealed class JwtTokenIssuer(IConfiguration configuration)
{
    public (string Token, DateTimeOffset ExpiresAtUtc) Issue(
        ApplicationUser user,
        string authenticationMethod,
        bool mfaPending)
    {
        var issuer = Required("Authentication:Jwt:Issuer");
        var audience = Required("Authentication:Jwt:Audience");
        var signingKey = Required("Authentication:Jwt:SigningKey");
        var keyBytes = Encoding.UTF8.GetBytes(signingKey);
        if (keyBytes.Length < 32)
            throw new InvalidOperationException("JWT signing key must contain at least 32 UTF-8 bytes.");

        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(mfaPending ? 5 : 15);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new("amr", authenticationMethod)
        };
        if (mfaPending)
            claims.Add(new Claim("mfa_pending", "true"));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            now,
            expires,
            credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), new DateTimeOffset(expires));
    }

    private string Required(string key) =>
        !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException($"Required configuration '{key}' is missing.");
}
