using System.Net;
using MimeKit;

namespace QBWallet.WebApi.Logging;

/// <summary>Kept in Vault as one JSON document, because it holds the mail server password.</summary>
public sealed record LogSettings
{
    public static readonly string[] Levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];
    public static readonly string[] MailSecurity = ["StartTls", "Tls", "None"];

    public string MinimumLevel { get; init; } = "Information";
    public string FrameworkLevel { get; init; } = "Warning";
    public bool LogAllRequests { get; init; }
    public int SlowRequestMs { get; init; } = 3000;
    public int RetentionDays { get; init; } = 30;
    public int MaxSpoolMegabytes { get; init; } = 200;
    public int DatabaseCheckSeconds { get; init; } = 15;
    public bool AlertsEnabled { get; init; } = true;
    public bool AlertAdministrators { get; init; } = true;
    public string[] AlertRecipients { get; init; } = [];
    public SmtpSettings Smtp { get; init; } = new();

    public string? Validate()
    {
        if (!Levels.Contains(MinimumLevel) || !Levels.Contains(FrameworkLevel))
            return "Choose a listed log level.";
        if (SlowRequestMs is < 100 or > 600_000 || RetentionDays is < 1 or > 3650 || MaxSpoolMegabytes is < 1 or > 10_000
            || DatabaseCheckSeconds is < 5 or > 3600)
            return "Slow request is 100 to 600000 ms, retention 1 to 3650 days, spool 1 to 10000 MB and database check 5 to 3600 seconds.";
        if (AlertRecipients.Length > 20 || !AlertRecipients.All(IsAddress))
            return "List at most 20 valid email addresses.";
        if (Smtp.Host.Length == 0)
            return null;
        if (Smtp.Port is < 1 or > 65535 || !MailSecurity.Contains(Smtp.Security) || !IsAddress(Smtp.From))
            return "The mail server needs a port, a security mode and a valid From address.";
        var loopback = Smtp.Host == "localhost" || (IPAddress.TryParse(Smtp.Host, out var ip) && IPAddress.IsLoopback(ip));
        return Smtp.Security == "None" && !loopback ? "Unencrypted mail is allowed only to a server on this machine." : null;
    }

    private static bool IsAddress(string value) =>
        value.Contains('@') && value.Length <= 254 && MailboxAddress.TryParse(value, out _);
}

public sealed record SmtpSettings
{
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; } = 587;
    public string Security { get; init; } = "StartTls";
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string From { get; init; } = string.Empty;
}
