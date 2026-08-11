using Microsoft.Extensions.Logging;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Domain.Mail.Models;
using rip.ge.Messaging.Contracts.Messages;

namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// Log-only "welcome email" side-effect that mirrors the API's
/// <see cref="rip.ge.Infrastructure.Mail.Services.PlaceholderMailClient"/>
/// pattern. Replace with a real mail provider (or an <see cref="IMailClient"/>
/// call) when email is wired up.
/// </summary>
public sealed class WelcomeEmailHandler(ILogger<WelcomeEmailHandler> logger) : IUserRegisteredMessageHandler
{
    public Task HandleAsync(UserRegisteredMessage message, CancellationToken cancellationToken = default)
    {
        var mail = new Mail(
            Subject: "Welcome to rip.ge!",
            Body: $"Hi {message.Name}, welcome to rip.ge! Your account {message.UserName} is ready.",
            Recipients: [new Recipient(message.Name, message.Email)]);

        var recipients = string.Join(", ", mail.Recipients.Select(r => r.Email));

        logger.LogInformation(
            "[WelcomeEmailHandler] Pretending to send welcome email to {Recipients} " +
            "with subject \"{Subject}\" for user {UserId} (message {MessageId}). " +
            "Configure a real mail provider to actually send it.",
            recipients, mail.Subject, message.UserId, message.MessageId);

        return Task.CompletedTask;
    }
}
