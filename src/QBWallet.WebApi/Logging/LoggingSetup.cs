using System.Diagnostics;

namespace QBWallet.WebApi.Logging;

public static class LoggingSetup
{
    private const string RequestCategory = "QBWallet.Requests";

    public static void AddAppLogging(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var directory = builder.Configuration["Logging:Spool:Directory"]
            ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "logspool");
        services.AddHttpContextAccessor();
        services.AddSingleton<SystemStatus>();
        services.AddSingleton<LogQueue>();
        services.AddSingleton(new LogSpool(directory));
        services.AddSingleton<ILogStore, DatabaseLogStore>();
        services.AddSingleton<ISettingsVault, SettingsVault>();
        services.AddSingleton<IAlertMailer, SmtpAlertMailer>();
        services.AddSingleton<AlertService>();
        services.AddSingleton<ILoggerProvider, DatabaseLoggerProvider>();
        // The level is chosen in the admin screen, so this provider is not limited by appsettings.
        builder.Logging.AddFilter<DatabaseLoggerProvider>(null, LogLevel.Trace);
        services.AddHostedService<VaultMonitor>();
        services.AddHostedService<DatabaseMonitor>();
        services.AddHostedService<LogWriter>();
    }

    /// <summary>Nothing is served while Vault is unavailable.</summary>
    public static void UseVaultGate(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (!context.RequestServices.GetRequiredService<SystemStatus>().VaultAvailable
            && !context.Request.Path.StartsWithSegments("/health"))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { offline = true, error = "The application is offline. Try again later." });
            return;
        }
        await next();
    });

    /// <summary>Records changes and problems; query strings are left out because they can carry tokens.</summary>
    public static void UseRequestLogging(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(RequestCategory);
        app.Use(async (context, next) =>
        {
            var timer = Stopwatch.StartNew();
            // Exceptions pass through to the exception handler, which logs them.
            await next();
            var request = context.Request;
            if (HttpMethods.IsOptions(request.Method) || request.Path.StartsWithSegments("/health"))
                return;
            var settings = context.RequestServices.GetRequiredService<SystemStatus>().Settings;
            var code = context.Response.StatusCode;
            var level = code >= 500 ? LogLevel.Error
                : timer.ElapsedMilliseconds >= settings.SlowRequestMs || code is 403 or 429 ? LogLevel.Warning
                : !HttpMethods.IsGet(request.Method) || settings.LogAllRequests ? LogLevel.Information
                : LogLevel.Debug;
            logger.Log(level, "{Method} {Path} returned {StatusCode} in {Elapsed} ms",
                request.Method, request.Path.Value, code, timer.ElapsedMilliseconds);
        });
    }
}
