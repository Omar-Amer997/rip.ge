using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using rip.ge.Api.Tests.Stubs;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Infrastructure;
using rip.ge.Messaging;
using Testcontainers.PostgreSql;

namespace rip.ge.Api.Tests;

public class ApiWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _pgContainer = new PostgreSqlBuilder()
        .WithDatabase("testdb")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public async Task InitializeAsync()
    {
        await _pgContainer.StartAsync();
    }

    public new async Task DisposeAsync()
    {
        await _pgContainer.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Remove existing ApplicationDbContext registration
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            if (descriptor is not null)
                services.Remove(descriptor);

            // Register ApplicationDbContext with Testcontainer's connection string
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseNpgsql(_pgContainer.GetConnectionString()));

            descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IVerificationTokenSender));
            if (descriptor is not null)
                services.Remove(descriptor);

            services.AddSingleton<IVerificationTokenSender, VerificationTokenSenderStub>();
            services.RemoveAll<IMessagePublisher>();
            services.AddSingleton<IMessagePublisher, NoopMessagePublisher>();
        });
    }

    private sealed class NoopMessagePublisher : IMessagePublisher
    {
        public Task PublishAsync<T>(string messageType, T payload, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
