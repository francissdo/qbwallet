using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Bitcoin;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Logging;
using QBWallet.WebApi.Security;

var builder = WebApplication.CreateBuilder(args);
if (args is ["grant-admin", var emailOrUserId])
    return await AdminBootstrap.GrantAsync(Required(builder.Configuration, "ConnectionStrings:WalletDb"), emailOrUserId);

var signingKey = Required(builder.Configuration, "Authentication:Jwt:SigningKey");
if (Encoding.UTF8.GetByteCount(signingKey) < 32)
    throw new InvalidOperationException("Authentication:Jwt:SigningKey must contain at least 32 UTF-8 bytes.");

var issuer = Required(builder.Configuration, "Authentication:Jwt:Issuer");
var audience = Required(builder.Configuration, "Authentication:Jwt:Audience");
var connectionString = Required(builder.Configuration, "ConnectionStrings:WalletDb");
var frontendOrigin = builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173";
if (builder.Configuration["Vault:Address"] is not null)
    VaultClientFactory.ValidateAddress(builder.Configuration, builder.Environment);

builder.AddAppLogging();
builder.Services.AddDbContext<WalletDbContext>(options => options.UseSqlServer(connectionString));
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.Password.RequiredLength = 14;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<WalletDbContext>()
    .AddDefaultTokenProviders();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    })
    .AddGoogle(options =>
    {
        options.ClientId = Required(builder.Configuration, "Authentication:Google:ClientId");
        options.ClientSecret = Required(builder.Configuration, "Authentication:Google:ClientSecret");
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = "/signin-google";
        options.SaveTokens = false;
    })
    .AddFacebook(options =>
    {
        options.AppId = Required(builder.Configuration, "Authentication:Facebook:AppId");
        options.AppSecret = Required(builder.Configuration, "Authentication:Facebook:AppSecret");
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = "/signin-facebook";
        options.SaveTokens = false;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("MfaCompleted", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("amr", "mfa"));
    options.AddPolicy("MfaPending", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("mfa_pending", "true"));
    options.AddPolicy("Admin", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("amr", "mfa").AddRequirements(new AdminRequirement()));
});
builder.Services.AddScoped<IAuthorizationHandler, AdminRequirementHandler>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("mfa", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.User.FindFirstValue("sub")
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("marketplace-checkout", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue("sub") ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("lottery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue("sub") ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("marketplace-upload", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue("sub") ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(frontendOrigin).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddProblemDetails();
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddControllers();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddHttpClient("resilient").AddStandardResilienceHandler();
builder.Services.AddHttpClient("bitcoin-regtest", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton(provider => new RegtestNodeClient(
    builder.Configuration.GetValue<bool>("Bitcoin:Regtest:Enabled"),
    builder.Configuration["Bitcoin:Regtest:RpcUrl"],
    builder.Configuration["Bitcoin:Regtest:RpcUser"],
    builder.Configuration["Bitcoin:Regtest:RpcPassword"],
    provider.GetRequiredService<IHttpClientFactory>().CreateClient("bitcoin-regtest")));

builder.Services.AddSingleton<JwtTokenIssuer>();
builder.Services.AddSingleton<IDataKeyProtector, VaultTransitKeyProtector>();
builder.Services.AddSingleton<QBWallet.Application.Security.ICryptoProvider, AesGcmCryptoProvider>();
builder.Services.AddSingleton<QBWallet.Application.Security.ICryptoProvider, ChaCha20Poly1305CryptoProvider>();
builder.Services.AddSingleton<QBWallet.Application.Security.ICryptoProvider, VaultTransitCryptoProvider>();
builder.Services.AddSingleton<ICryptoProviderFactory, QBWallet.Infrastructure.Cryptography.CryptoProviderFactory>();
builder.Services.AddScoped<CryptoMigrationService>();
builder.Services.AddScoped<WalletKeyRotationService>();
builder.Services.AddScoped<RegtestWalletService>();

var app = builder.Build();

app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Cache-Control"] = "no-store";
    await next();
});

app.UseHttpsRedirection();
app.UseCors();
app.UseVaultGate();
app.UseRequestLogging();
app.UseAuthentication();
app.UseRateLimiter();
// Suspension applies at once, without waiting for the access token to expire.
app.Use(async (context, next) =>
{
    if (context.User.TryGetUserId(out var userId)
        && await context.RequestServices.GetRequiredService<WalletDbContext>().Users
            .AnyAsync(user => user.Id == userId && user.IsSuspended, context.RequestAborted))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error = "Your account is suspended. Contact support." });
        return;
    }
    await next();
});
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health/live", () => Results.Text("Healthy"));
app.MapGet("/health/ready", async (WalletDbContext db, SystemStatus system, CancellationToken cancellationToken) =>
    system.VaultAvailable && await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Text("Healthy")
        : Results.Text("Unhealthy", statusCode: StatusCodes.Status503ServiceUnavailable));

app.Run();
return 0;

static string Required(IConfiguration configuration, string key) =>
    !string.IsNullOrWhiteSpace(configuration[key])
        ? configuration[key]!
        : throw new InvalidOperationException($"Required configuration '{key}' is missing.");

public partial class Program
{
}
