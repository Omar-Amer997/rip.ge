using Microsoft.AspNetCore.Builder;
using Test.Api.Security;
using Test.Api.Security.Models.Configurations;
using Test.Infrastructure.Mail.Models;

namespace Test.Api.ServiceRegistration;

internal static class ConfigurationsExtensions
{
    internal static void AddConfigurations(this WebApplicationBuilder builder)
    {
        builder.AddSecurityConfigurations();
        builder.AddMailConfigurations();
        builder.AddClientConfigurations();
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
