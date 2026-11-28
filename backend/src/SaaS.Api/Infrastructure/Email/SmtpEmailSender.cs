using System.Net.Mail;
using SaaS.SharedKernel;

namespace SaaS.Api.Infrastructure.Email;

public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public string FromAddress { get; set; } = "no-reply@vibekernl.local";
    public string FromName { get; set; } = "VibeKernl SaaS";
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Wolverine outbox handler that delivers transactional emails to Mailpit/SMTP.
/// </summary>
public sealed class SendEmailHandler(
    SmtpOptions options,
    ILogger<SendEmailHandler> logger)
{
    public async Task Handle(SendEmailIntegrationEvent message, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            logger.LogInformation("SMTP disabled; skipping email to {ToEmail} ({Subject})", message.ToEmail, message.Subject);
            return;
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(options.FromAddress, options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true
        };
        mail.To.Add(message.ToEmail);

        using var client = new SmtpClient(options.Host, options.Port);
        await client.SendMailAsync(mail, cancellationToken);
    }
}
