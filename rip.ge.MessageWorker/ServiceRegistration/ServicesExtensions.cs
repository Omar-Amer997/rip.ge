using rip.ge.Messaging.Consuming;
using rip.ge.MessageWorker.Data;
using rip.ge.MessageWorker.Handlers;
using rip.ge.MessageWorker.Health;

namespace rip.ge.MessageWorker.ServiceRegistration;

internal static class ServicesExtensions
{
    internal static void AddWorkerServices(this IServiceCollection services)
    {
        services.AddScoped<IProcessedMessageStore, ProcessedMessageStore>();
        services.AddScoped<IMessageHandler, UserRegisteredMessageHandler>();
        services.AddScoped<ProcessedMessageDbContextHealthCheck>();
        services.AddHealthChecks().AddCheck<ProcessedMessageDbContextHealthCheck>("worker_db");
    }
}
