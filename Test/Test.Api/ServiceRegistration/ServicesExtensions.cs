using Test.Api.Security;
using Test.Domain.Mail.Interfaces;
using Test.Infrastructure.Mail.Services;

namespace Test.Api.ServiceRegistration;

internal static class ServicesExtensions
{
    internal static void AddServices(this IServiceCollection services)
    {
        services.AddScoped<IMailClient, PlaceholderMailClient>();
        services.AddSecurityServices();

        // Register your application services here, e.g.:
        // services.AddScoped<IMyRepository, MyRepository>();
        // services.AddScoped<IMyService, MyService>();
    }
}
