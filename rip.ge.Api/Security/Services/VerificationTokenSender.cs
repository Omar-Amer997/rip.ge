using Microsoft.Extensions.Options;
using rip.ge.Api.Security.Models.Configurations;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Domain.Mail.Models;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Domain.Users.Models;

namespace rip.ge.Api.Security.Services;

public class VerificationTokenSender(
    IOptions<ClientConfigurations> clientConfigurations,
    IMailClient mailClient,
    ILogger<VerificationTokenSender> logger)
    : IVerificationTokenSender
{
    public async Task SendToken(User user, string token)
    {
        var _clientConfigurations = clientConfigurations.Value
                                    ?? throw new InvalidOperationException("ClientConfigurations are not set.");
        var verificationLink = $"{_clientConfigurations.Url}/verify-email" +
                               $"?userId={Uri.EscapeDataString(user.Id.ToString())}&token={Uri.EscapeDataString(token)}";

        var htmlContent = GenerateEmailBody(verificationLink);
        var mail = new Mail("Verify your email address", htmlContent, [new Recipient(user.Name, user.Email!)]);

        try
        {
            await mailClient.Send(mail);
        }
        catch (Exception ex)
        {
            // Log the exception or handle it as needed
            logger.LogError(ex, "Failed to send verification email to user {UserId}", user.Id);
            throw new Exception("Failed to send verification email", ex);
        }
    }

    private static string GenerateEmailBody(string verificationLink)
    {
        return $"""
                <html>
                    <body>
                        <h1>Confirm your email</h1>
                        <p>Please confirm your email address by clicking the link below:</p>
                        <a href="{verificationLink}">Verify your email address</a>
                        <p>If you did not create an account, you can safely ignore this email.</p>
                    </body>
                </html>
                """;
    }
}
