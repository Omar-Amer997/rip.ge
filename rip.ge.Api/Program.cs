using EvolveDb;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.EntityFrameworkCore;
using rip.ge.Api;
using rip.ge.Api.Messaging.HealthChecks;
using rip.ge.Api.Middlewares;
using rip.ge.Api.Security;
using rip.ge.Api.ServiceRegistration;
using rip.ge.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Register Configurations
builder.AddConfigurations();

// Register Security modules
builder.AddSecurity();

// Register DbContext
builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseNpgsql(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            o => o.UseRelationalNulls())
        .UseSnakeCaseNamingConvention();
});

// Register Application modules
builder.Services.AddServices();

// Register health checks
builder.Services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");

// Register HTTP Modules
builder.Services.AddHttpContextAccessor();
builder.Services.AddSwaggerGen();
builder.Services.AddControllers(options =>
{
    options.Conventions.Add(new RouteTokenTransformerConvention(new KebabCaseParameterTransformer()));
});

// Build WebApplication
var app = builder.Build();

// Migrate Database
using var scope = app.Services.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
var migrationsPath = Path.Combine(AppContext.BaseDirectory, "Migrations");
var evolve = new Evolve(db.Database.GetDbConnection(), Console.WriteLine)
{
    Locations = [migrationsPath],
    IsEraseDisabled = true,
};
evolve.Migrate();
await db.Database.EnsureCreatedAsync();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");
app.UseMiddleware<ExceptionHandlingMiddleware>();

await app.RunAsync();

public partial class Program;
