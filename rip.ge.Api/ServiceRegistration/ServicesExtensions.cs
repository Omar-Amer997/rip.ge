using rip.ge.Api.Security;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Infrastructure.Mail.Services;
using rip.ge.Messaging;

namespace rip.ge.Api.ServiceRegistration;

internal static class ServicesExtensions
{
    internal static void AddServices(this IServiceCollection services)
    {
        services.AddScoped<IMailClient, PlaceholderMailClient>();
        services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
        services.AddSecurityServices();

        // Register your application services here, e.g.:
        // services.AddScoped<IMyRepository, MyRepository>();
        // services.AddScoped<IMyService, MyService>();
    }
}
