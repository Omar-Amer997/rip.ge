using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using rip.ge.Messaging.Configuration;
using rip.ge.Messaging.Connection;
using rip.ge.Messaging.Health;
using rip.ge.Messaging.Publishing;

namespace rip.ge.Messaging.DependencyInjection;

public static class MessageQueueServiceCollectionExtensions
{
    public static IServiceCollection AddMessageQueue(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MessageQueueConfigurations>(configuration.GetSection("MessageQueue"));
        services.AddSingleton<MessageQueueConnection>();
        services.AddSingleton<IMessageBusPublisher, RabbitMqMessagePublisher>();
        services.AddSingleton<MessageQueueHealthCheck>();
        services.AddHealthChecks().AddCheck<MessageQueueHealthCheck>("message_queue");
        return services;
    }
}
