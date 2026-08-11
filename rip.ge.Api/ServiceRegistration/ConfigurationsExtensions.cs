using Microsoft.AspNetCore.Builder;
using rip.ge.Api.Security;
using rip.ge.Api.Security.Models.Configurations;
using rip.ge.Infrastructure.Mail.Models;
using rip.ge.Messaging.Contracts.Configuration;

namespace rip.ge.Api.ServiceRegistration;

internal static class ConfigurationsExtensions
{
    internal static void AddConfigurations(this WebApplicationBuilder builder)
    {
        builder.AddSecurityConfigurations();
        builder.AddMailConfigurations();
        builder.AddClientConfigurations();
        builder.AddMessagingConfigurations();
    }

    private static void AddMessagingConfigurations(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("Messaging");
        builder.Services.Configure<MessagingConfigurations>(options);
    }

    private static void AddMailConfigurations(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("Mail");
        builder.Services.Configure<MailConfigurations>(options);
    }

    private static void AddClientConfigurations(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("Client");
        builder.Services.Configure<ClientConfigurations>(options);
    }
}
