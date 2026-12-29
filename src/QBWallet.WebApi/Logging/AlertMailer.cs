using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace QBWallet.WebApi.Logging;

public interface IAlertMailer
{
    Task SendAsync(SmtpSettings smtp, IReadOnlyCollection<string> recipients, string subject, string body,
        CancellationToken cancellationToken);
}

public sealed class SmtpAlertMailer : IAlertMailer
{
    public async Task SendAsync(SmtpSettings smtp, IReadOnlyCollection<string> recipients, string subject, string body,
        CancellationToken cancellationToken)
    {
        using var message = new MimeMessage { Subject = subject, Body = new TextPart("plain") { Text = body } };
        message.From.Add(MailboxAddress.Parse(smtp.From));
        // Blind copies keep administrators' addresses from each other and from forwarded mail.
        message.To.Add(MailboxAddress.Parse(smtp.From));
        message.Bcc.AddRange(recipients.Select(MailboxAddress.Parse));

        using var client = new SmtpClient { Timeout = 15_000 };
        var security = smtp.Security switch
        {
            "Tls" => SecureSocketOptions.SslOnConnect,
            "None" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls
        };
        await client.ConnectAsync(smtp.Host, smtp.Port, security, cancellationToken);
        if (smtp.Username.Length > 0)
            await client.AuthenticateAsync(smtp.Username, smtp.Password, cancellationToken);
        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}

/// <summary>Administrator addresses are remembered while the database works, because alerts are sent when it does not.</summary>
public sealed class AlertService(IAlertMailer mailer, SystemStatus status, ILogger<AlertService> logger)
{
    public string[] KnownAdministrators { get; set; } = [];

    public string[] Recipients()
    {
        var settings = status.Settings;
        IEnumerable<string> all = settings.AlertRecipients;
        if (settings.AlertAdministrators)
            all = all.Concat(KnownAdministrators);
        return all.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <returns>What happened, for the admin screen.</returns>
    public async Task<string> SendAsync(string subject, string body, int attempts, CancellationToken cancellationToken)
    {
        var smtp = status.Settings.Smtp;
        var recipients = Recipients();
        if (smtp.Host.Length == 0 || recipients.Length == 0)
            return Report("Not sent: set a mail server and at least one recipient.");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await mailer.SendAsync(smtp, recipients, subject, body, cancellationToken);
                return Report($"Sent to {recipients.Length} recipient(s).");
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Alert email attempt {Attempt} failed.", attempt);
                if (attempt >= attempts)
                    return Report("Failed: the mail server did not accept the message. See the log.");
                await Task.Delay(TimeSpan.FromSeconds(20), cancellationToken);
            }
        }
    }

    private string Report(string outcome)
    {
        status.LastAlert = $"{DateTimeOffset.UtcNow:u} {outcome}";
        if (!outcome.StartsWith("Sent", StringComparison.Ordinal))
            logger.LogWarning("Alert email: {Outcome}", outcome);
        return outcome;
    }
}
