using Microsoft.AspNetCore.Builder;
using rip.ge.Api.Security;
using rip.ge.Api.Security.Models.Configurations;
using rip.ge.Infrastructure.Mail.Models;
using rip.ge.Messaging.Configuration;

namespace rip.ge.Api.ServiceRegistration;

internal static class ConfigurationsExtensions
{
    internal static void AddConfigurations(this WebApplicationBuilder builder)
    {
        builder.AddSecurityConfigurations();
        builder.AddMailConfigurations();
        builder.AddClientConfigurations();
        builder.AddMessageQueueConfigurations();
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

    private static void AddMessageQueueConfigurations(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("MessageQueue");
        builder.Services.Configure<MessageQueueConfigurations>(options);
    }
}
