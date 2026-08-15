using Microsoft.Extensions.Configuration;
using rip.ge.Api.Security;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Infrastructure.Mail.Services;
using rip.ge.Messaging.DependencyInjection;

namespace rip.ge.Api.ServiceRegistration;

internal static class ServicesExtensions
{
    internal static void AddServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IMailClient, PlaceholderMailClient>();
        services.AddSecurityServices();
        services.AddMessageQueue(configuration);

        // Register your application services here, e.g.:
        // services.AddScoped<IMyRepository, MyRepository>();
        // services.AddScoped<IMyService, MyService>();
    }
}
