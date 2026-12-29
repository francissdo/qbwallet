using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    JwtTokenIssuer tokenIssuer,
    IConfiguration configuration,
    WalletDbContext db,
    ILogger<AuthController> logger) : ControllerBase
{
    [HttpGet("external/{provider}")]
    [AllowAnonymous]
    public IActionResult ExternalLogin(string provider)
    {
        var scheme = provider.ToLowerInvariant() switch
        {
            "google" => "Google",
            "facebook" => "Facebook",
            _ => null
        };
        if (scheme is null)
            return BadRequest(new { error = "Unsupported external identity provider." });

        var callbackUrl = new Uri(new Uri(Required("Api:PublicOrigin").TrimEnd('/') + "/"),
            "api/auth/external-callback").AbsoluteUri;
        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            scheme,
            callbackUrl);
        return Challenge(properties, scheme);
    }

    [HttpGet("external-callback")]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalCallback()
    {
        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
        {
            logger.LogWarning("External sign-in did not complete.");
            return Unauthorized(new { error = "External authentication did not complete." });
        }

        var user = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
        if (user?.IsSuspended == true)
        {
            logger.LogWarning("Suspended user {UserId} tried to sign in.", user.Id);
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Your account is suspended. Contact support." });
        }
        if (user is null)
        {
            if (!(await db.CurrentAppSettingsAsync(HttpContext.RequestAborted)).RegistrationOpen)
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "New registrations are closed." });

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (!string.IsNullOrWhiteSpace(email) && await userManager.FindByEmailAsync(email) is not null)
                return Conflict(new { error = "Sign in using the identity provider already linked to this account." });

            user = new ApplicationUser
            {
                UserName = $"external_{Guid.NewGuid():N}",
                Email = email
            };
            var created = await userManager.CreateAsync(user);
            if (!created.Succeeded)
                return BadRequest(new { errors = created.Errors.Select(error => error.Code) });

            var linked = await userManager.AddLoginAsync(user, info);
            if (!linked.Succeeded)
            {
                await userManager.DeleteAsync(user);
                return BadRequest(new { errors = linked.Errors.Select(error => error.Code) });
            }
            logger.LogInformation("User {UserId} registered with {Provider}.", user.Id, info.LoginProvider);
        }

        var pendingToken = tokenIssuer.Issue(user, "oauth", mfaPending: true);
        var frontendOrigin = new Uri(Required("Frontend:Origin"));
        var redirect = new Uri(frontendOrigin, "/auth/callback").AbsoluteUri +
                       $"#pending={Uri.EscapeDataString(pendingToken.Token)}";
        return Redirect(redirect);
    }

    [HttpGet("mfa/setup")]
    [Authorize(Policy = "MfaPending")]
    public async Task<IActionResult> SetupMfa()
    {
        var user = await GetCurrentUserAsync();
        if (user is null)
            return Unauthorized();
        if (await userManager.GetTwoFactorEnabledAsync(user))
            return Conflict(new { error = "MFA is already enabled. Verify your authenticator code." });

        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key))
        {
            var reset = await userManager.ResetAuthenticatorKeyAsync(user);
            if (!reset.Succeeded)
                return BadRequest(new { errors = reset.Errors.Select(error => error.Code) });
            key = await userManager.GetAuthenticatorKeyAsync(user);
        }
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Identity did not return an authenticator key.");

        var issuer = Uri.EscapeDataString(configuration["Authentication:Issuer"] ?? "QBWallet");
        var account = Uri.EscapeDataString(user.Email ?? user.UserName ?? user.Id.ToString());
        var uri = $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6";
        return Ok(new { sharedKey = key, authenticatorUri = uri });
    }

    [HttpPost("mfa/verify")]
    [Authorize(Policy = "MfaPending")]
    [EnableRateLimiting("mfa")]
    public async Task<IActionResult> VerifyMfa(
        [FromBody] VerifyMfaRequest request,
        [FromServices] IValidator<VerifyMfaRequest> validator)
    {
        var validation = await validator.ValidateAsync(request, HttpContext.RequestAborted);
        if (!validation.IsValid)
            return BadRequest(new ValidationProblemDetails(validation.ToDictionary()));

        var user = await GetCurrentUserAsync();
        if (user is null)
            return Unauthorized();

        var code = request.Code.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);
        if (await userManager.IsLockedOutAsync(user))
            return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Too many invalid codes. Try again later." });

        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);
        if (!valid)
        {
            await userManager.AccessFailedAsync(user);
            logger.LogWarning("Invalid authenticator code for user {UserId}.", user.Id);
            return Unauthorized(new { error = "The authenticator code is invalid." });
        }
        await userManager.ResetAccessFailedCountAsync(user);

        if (!await userManager.GetTwoFactorEnabledAsync(user))
        {
            var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);
            if (!enabled.Succeeded)
                return BadRequest(new { errors = enabled.Errors.Select(error => error.Code) });
        }

        var accessToken = tokenIssuer.Issue(user, "mfa", mfaPending: false);
        logger.LogInformation("User {UserId} signed in.", user.Id);
        return Ok(new
        {
            accessToken = accessToken.Token,
            expiresAtUtc = accessToken.ExpiresAtUtc
        });
    }

    private async Task<ApplicationUser?> GetCurrentUserAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(userId, out var id) ? await userManager.FindByIdAsync(id.ToString()) : null;
    }

    private string Required(string key) =>
        !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException($"Required configuration '{key}' is missing.");
}

public sealed record VerifyMfaRequest(string Code);

public sealed class VerifyMfaRequestValidator : AbstractValidator<VerifyMfaRequest>
{
    public VerifyMfaRequestValidator()
    {
        RuleFor(request => request.Code)
            .NotEmpty()
            .Matches(@"^[0-9 -]{6,8}$");
    }
}
