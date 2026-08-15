using Microsoft.AspNetCore.Builder;
using rip.ge.Messaging.Configuration;

namespace rip.ge.MessageWorker.ServiceRegistration;

internal static class ConfigurationsExtensions
{
    internal static void AddConfigurations(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("MessageQueue");
        builder.Services.Configure<MessageQueueConfigurations>(options);
    }
}
