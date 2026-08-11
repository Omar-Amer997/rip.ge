using Microsoft.AspNetCore.Builder;
using rip.ge.Infrastructure.Messaging.Services;
using rip.ge.Messaging.Contracts.Configuration;
using rip.ge.Messaging.Worker.Consumers;
using rip.ge.Messaging.Worker.HealthChecks;
using rip.ge.Messaging.Worker.Messaging;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog: console output mirrors the API's logging setup.
builder.Host.UseSerilog((context, services, configuration) =>
    configuration.WriteTo.Console());

// Messaging configuration
builder.Services.Configure<MessagingConfigurations>(
    builder.Configuration.GetSection("Messaging"));

// Consumer pipeline
builder.Services.AddSingleton<RabbitMqChannelProvider>();
builder.Services.AddSingleton<MessagingTopologyInitializer>();
builder.Services.AddSingleton<IIdempotencyStore>(new InMemoryIdempotencyStore());
builder.Services.AddScoped<IUserRegisteredMessageHandler, WelcomeEmailHandler>();

builder.Services.AddSingleton<UserRegisteredMessageConsumer>();
builder.Services.AddHostedService(services => services.GetRequiredService<UserRegisteredMessageConsumer>());

// Health checks
builder.Services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");

var app = builder.Build();

app.MapHealthChecks("/health");

await app.RunAsync();

public partial class Program;
