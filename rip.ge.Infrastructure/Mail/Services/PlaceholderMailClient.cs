using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Infrastructure.Mail.Models;
using Task = System.Threading.Tasks.Task;

namespace rip.ge.Infrastructure.Mail.Services;

/// <summary>
/// Placeholder <see cref="IMailClient"/> implementation.
/// It only logs the outgoing mail instead of sending it, so the app runs
/// end-to-end without an email provider configured. Replace this with a real
/// provider (Brevo, SendGrid, SMTP, ...) when wiring up email for your project.
/// </summary>
public class PlaceholderMailClient(
    ILogger<PlaceholderMailClient> logger,
    IOptions<MailConfigurations> configurations) : IMailClient
{
    public Task Send(Domain.Mail.Models.Mail mail)
    {
        var config = configurations.Value;
        var recipients = string.Join(", ", mail.Recipients.Select(r => r.Email));

        logger.LogInformation(
            "[PlaceholderMailClient] Pretending to send email from {SenderName} <{SenderEmail}> " +
            "to {Recipients} with subject \"{Subject}\". Configure a real mail provider to actually send it.",
            config.SenderName, config.SenderEmail, recipients, mail.Subject);

        return Task.CompletedTask;
    }
}
