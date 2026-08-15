using EvolveDb;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using rip.ge.Messaging.Consuming;
using rip.ge.Messaging.DependencyInjection;
using rip.ge.MessageWorker.Data;
using rip.ge.MessageWorker.ServiceRegistration;

var builder = WebApplication.CreateBuilder(args);

// Register Configurations
builder.AddConfigurations();

// Register Message Queue
builder.Services.AddMessageQueue(builder.Configuration);

// Register DbContext
builder.Services.AddDbContext<ProcessedMessageDbContext>(options =>
{
    options.UseNpgsql(
            builder.Configuration.GetConnectionString("WorkerDb"),
            o => o.UseRelationalNulls())
        .UseSnakeCaseNamingConvention();
});

// Register Application modules
builder.Services.AddWorkerServices();

// Register Message Consumer
builder.Services.AddHostedService<MessageQueueConsumer>();

// Build WebApplication
var app = builder.Build();

// Migrate Database
using var scope = app.Services.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<ProcessedMessageDbContext>();
var migrationsPath = Path.Combine(AppContext.BaseDirectory, "Migrations");
var evolve = new Evolve(db.Database.GetDbConnection(), Console.WriteLine)
{
    Locations = [migrationsPath],
    IsEraseDisabled = true,
};
evolve.Migrate();
await db.Database.EnsureCreatedAsync();

app.MapHealthChecks("/health");

await app.RunAsync();

public partial class Program;
