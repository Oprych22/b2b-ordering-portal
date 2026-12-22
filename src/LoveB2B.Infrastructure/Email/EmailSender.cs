using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LoveB2B.Infrastructure.Email;

public class EmailSettings
{
    /// <summary>SMTP host; when empty, emails are written to the log instead of sent.</summary>
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 25;
    public string From { get; set; } = "orders@loveb2b.localhost";
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>Plain-text email over SMTP. Locally this points at Mailpit, which catches everything.</summary>
public class SmtpEmailSender(IOptions<EmailSettings> options, ILogger<SmtpEmailSender> log) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var settings = options.Value;
        if (string.IsNullOrEmpty(settings.SmtpHost))
        {
            log.LogInformation("Email not sent (no SMTP host). To: {To}. Subject: {Subject}.\n{Body}", to, subject, body);
            return;
        }

        using var client = new SmtpClient(settings.SmtpHost, settings.SmtpPort);
        using var message = new MailMessage(settings.From, to, subject, body);
        try
        {
            await client.SendMailAsync(message, ct);
        }
        catch (SmtpException ex)
        {
            // An email failure must not lose an order or an invite; staff can resend from the admin area.
            log.LogError(ex, "Could not send email to {To}: {Subject}", to, subject);
        }
    }
}
