using rip.ge.Api.Security;
using rip.ge.Domain.Mail.Interfaces;
using rip.ge.Domain.Messaging.Interfaces;
using rip.ge.Infrastructure.Mail.Services;
using rip.ge.Infrastructure.Messaging.Services;

namespace rip.ge.Api.ServiceRegistration;

internal static class ServicesExtensions
{
    internal static void AddServices(this IServiceCollection services)
    {
        services.AddScoped<IMailClient, PlaceholderMailClient>();
        services.AddSecurityServices();

        services.AddSingleton<RabbitMqChannelProvider>();
        services.AddScoped<IUserRegisteredMessagePublisher, RabbitMqUserRegisteredMessagePublisher>();

        // Register your application services here, e.g.:
        // services.AddScoped<IMyRepository, MyRepository>();
        // services.AddScoped<IMyService, MyService>();
    }
}
