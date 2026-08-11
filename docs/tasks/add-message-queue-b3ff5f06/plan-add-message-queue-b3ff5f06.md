# feature: add-message-queue

## Metadata
adw_id: `b3ff5f06`
document_description: `Create a new independent service project inside the existing solution. The existing application must communicate with the new service asynchronously through a message queue. Define the message contracts, producer and consumer responsibilities, queue/topic names, retry behavior, dead-letter handling, idempotency, configuration, logging, health checks, tests, and documentation. Preserve the existing application's behavior and follow the project's existing language, framework, naming, and folder conventions.`

## Description

The Task document asks to add a brand-new, independent **message-queue service project** to the existing `rip.ge.sln` solution (the same repository — no new repo/solution/worktree). The existing ASP.NET Core API (`rip.ge.Api`) must talk to the new service **asynchronously over a message queue**. The deliverable is not just code — it must also explicitly define and implement:

- the **message contracts** (shared message types)
- **producer** (in the API) and **consumer** (in the new service) responsibilities
- **queue/topic names** and the exchange/topology
- **retry behavior** and **dead-letter handling**
- **idempotency**
- **configuration**, **logging**, **health checks**, **tests**, and **documentation**

All of this must be done while **preserving the existing application's behavior** and following the repo's existing conventions (`.NET 9`, Rider-style kebab-case `rip.ge.*` project naming, layered projects `rip.ge.Domain` / `rip.ge.Infrastructure` / `rip.ge.Errors` / `rip.ge.Api`, Serilog, Testcontainers-based xUnit tests, DI via `*Extensions` classes, `appsettings.*.json` configuration).

## Objective

When this plan is complete:

1. A new independent service project `rip.ge.Messaging.Worker` exists in `rip.ge.sln` (same repo), plus a shared `rip.ge.Messaging.Contracts` library and a `rip.ge.Messaging.Worker.Tests` project.
2. The existing API publishes a `UserRegisteredMessage` on user signup (RabbitMQ), preserving the current signup HTTP behavior exactly.
3. The worker asynchronously consumes those messages, logs the "welcome email" side-effect (mirroring the existing `PlaceholderMailClient` pattern), and implements retry + dead-lettering + idempotency.
4. Configuration, logging, health checks, tests, and documentation cover every concern named in the Task document.
5. `dotnet build rip.ge.sln` and the test projects pass with zero regressions (existing behavior/tests preserved).

## Problem Statement

The application has no asynchronous, decoupled way to react to domain events. Work such as sending a welcome email currently lives inline in the request/response flow (a placeholder mail client that logs). There is no independent background service, no message broker integration, and no message-transport concerns (contracts, topology, retries, dead-lettering, idempotency) defined anywhere. The Task requires adding that capability without breaking the existing API contract or its tests, and without creating a separate repository or solution.

## Solution Statement

Add a RabbitMQ-backed messaging layer to the existing solution:

- **Broker**: RabbitMQ (dockerized via a restored `docker-compose.yml`), `rabbitmq:3-management`.
- **Contracts** (`rip.ge.Messaging.Contracts`): a `UserRegisteredMessage` record + `MessagingTopology` constants (exchange, routing key, queue names) + `MessagingConfigurations` options POCO. Shared by producer and consumer.
- **Producer** (inside `rip.ge.Api` via `rip.ge.Domain` interface + `rip.ge.Infrastructure` implementation): `IUserRegisteredMessagePublisher` published through `RabbitMqUserRegisteredMessagePublisher`. The `AuthenticationService.SignUp` flow publishes a `UserRegisteredMessage` after a successful signup. Publish failures are logged and swallowed so the existing HTTP signup behavior is unchanged (documented as an outbox-future trade-off).
- **Consumer** (new `rip.ge.Messaging.Worker`): a .NET 9 Worker service hosting a `BackgroundService` that consumes `rip.ge.messages`, enforces idempotency via an `IIdempotencyStore`, applies retry through a TTL + dead-letter topology, parks permanently-failed messages on a DLQ, logs with Serilog, and exposes a `/health` endpoint.
- **Tests**: xUnit + Testcontainers (`Testcontainers.RabbitMq`) for producer, consumer, idempotency, and retry/DLQ behavior; a unit test proving signup publishes the message.
- **Docs**: `docs/messaging/README.md` documenting contracts, topology, retry/DLQ, idempotency, config, health checks, and local run instructions.

### Message topology (authoritative)

| Kind | Name | Purpose |
|------|------|---------|
| Exchange | `rip.ge.messages` | direct exchange; producer publishes here |
| Queue | `rip.ge.messages` | main queue consumed by the worker; `x-dead-letter-exchange = rip.ge.messages.retry` |
| Exchange | `rip.ge.messages.retry` | direct exchange for retry routing |
| Queue | `rip.ge.messages.retry` | parking queue; `x-message-ttl = RetryQueueTtlSeconds` (30 s), `x-dead-letter-exchange = rip.ge.messages`, `x-dead-letter-routing-key = user.registered` (re-delivers back to main queue) |
| Exchange | `rip.ge.messages.dlx` | dead-letter exchange for permanently failed messages |
| Queue | `rip.ge.messages.dlq` | parked permanently-failed messages (manual ops/audit) |

- Routing keys: publish `user.registered`; main queue bound with `user.registered`; retry re-delivery key `user.registered`; DLQ key `user.registered.dlq`.
- Flow: publish → main queue → consumer. On transient failure, consumer `BasicReject(requeue=false)` → main queue's DLX routes it to `rip.ge.messages.retry` → after TTL it dead-letters back to the main queue (retry). Retry count is derived from the RabbitMQ `x-death` header. After `MaxRetries` (3), the consumer republishes to `rip.ge.messages.dlx` (routing key `user.registered.dlq`) and acks the original. Deserialization/poison messages go straight to the DLQ without retry.
- Idempotency: every `UserRegisteredMessage` carries a `MessageId`; the consumer's `IIdempotencyStore` (default `InMemoryIdempotencyStore`, TTL-based) ensures a message is processed exactly once per retention window. Duplicates are acked and skipped.

### Message contract

```csharp
namespace rip.ge.Messaging.Contracts.Messages;

/// <summary>
/// Published by rip.ge.Api after a user signs up; consumed by rip.ge.Messaging.Worker.
/// </summary>
public record UserRegisteredMessage(
    Guid MessageId,
    Guid UserId,
    string Email,
    string UserName,
    string Name,
    DateTime OccurredAtUtc);
```

### Producer publish pseudo-code

```csharp
public async Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default)
{
    try
    {
        var channel = await _channelProvider.GetChannelAsync(ct);      // lazily connected, auto-recovery on
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var properties = channel.CreateBasicProperties();
        properties.MessageId = message.MessageId.ToString();
        properties.ContentType = "application/json";
        properties.DeliveryMode = DeliveryModes.Persistent;

        await channel.BasicPublishAsync(
            exchange: MessagingTopology.ExchangeName,
            routingKey: MessagingTopology.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);

        _logger.LogInformation(
            "Published {MessageType} message {MessageId} for user {UserId}",
            nameof(UserRegisteredMessage), message.MessageId, message.UserId);
    }
    catch (Exception ex)
    {
        // Preserve existing API behavior: a broker outage must not fail signup.
        _logger.LogError(ex,
            "Failed to publish {MessageType} for user {UserId}",
            nameof(UserRegisteredMessage), message.UserId);
    }
}
```

### Consumer handler pseudo-code

```csharp
private async Task OnMessageAsync(BasicDeliverEventArgs ea, CancellationToken ct)
{
    // 1. Deserialize; poison messages (malformed/unparseable) go straight to DLQ.
    // 2. Idempotency: TryMarkAsync(message.MessageId) == false  => ack + log duplicate + return.
    // 3. handler.HandleAsync(message): on success ack.
    //    on transient failure:
    //        if RetryPolicy.ShouldRetry(properties)  => BasicRejectAsync(requeue: false)   // -> retry queue via DLX
    //        else                                     => republish to DLX + ack original
    //    on poison failure                            => republish to DLX + ack original
}
```

`RetryPolicy.ShouldRetry` reads the `x-death` header and returns true while the retry count for queue `rip.ge.messages` is `< MaxRetries` (3).

## Code Patterns to Follow

- **Project/layout conventions**: kebab-case `rip.ge.*` project names, `net9.0` TFM, `<Nullable>enable</Nullable>` + `<ImplicitUsings>enable</ImplicitUsings>` (see `rip.ge.Domain/rip.ge.Domain.csproj`).
- **Domain/Infrastructure split**: interfaces live in `rip.ge.Domain.*.Interfaces`, implementations in `rip.ge.Infrastructure`, wiring in `rip.ge.Api/ServiceRegistration/ServicesExtensions.cs` and `ConfigurationsExtensions.cs` (mirror the `Mail` + `IMailClient`/`PlaceholderMailClient` pattern).
- **Options pattern**: config POCO + `Configure<T>(builder.Configuration.GetSection(...))` — see `MailConfigurations` (`rip.ge.Infrastructure/Mail/Models/MailConfigurations.cs`) and `ConfigurationsExtensions.AddMailConfigurations`.
- **Worker SDK host**: `rip.ge.Api/Program.cs` already uses `Microsoft.NET.Sdk.Worker` + `WebApplication.CreateBuilder` — the new worker mirrors this host style.
- **Serilog**: use `Serilog.AspNetCore` 9.0.0 (already the repo's package) with console output; mirror the Api's logging setup.
- **Testing**: xUnit + `Testcontainers` (repo already uses `Testcontainers.PostgreSql` 4.5.0 in `rip.ge.Api.Tests`) — use `Testcontainers.RabbitMq` 4.5.0 for messaging integration tests. Stub pattern from `rip.ge.Api.Tests/Stubs/VerificationTokenSenderStub.cs`.
- **Errors**: `rip.ge.Errors` `Result`/`Error` primitives are used for domain operations; the messaging flow logs failures rather than returning errors (to preserve API behavior).

## Relevant Files

Use these files to complete the task:

- `rip.ge.sln` — add the three new projects (`dotnet sln rip.ge.sln add ...`). Also references `docker-compose.yml` as a Solution Item (currently missing; restore it).
- `rip.ge.Api/rip.ge.Api.csproj` — add `RabbitMQ.Client` package + `ProjectReference` to `rip.ge.Messaging.Contracts`.
- `rip.ge.Api/Program.cs` — add `MapHealthChecks("/health")`; keep all existing middleware/behavior intact.
- `rip.ge.Api/ServiceRegistration/ServicesExtensions.cs` — register `IUserRegisteredMessagePublisher`.
- `rip.ge.Api/ServiceRegistration/ConfigurationsExtensions.cs` — bind `Messaging` config section.
- `rip.ge.Api/appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json` — add `Messaging` section.
- `rip.ge.Domain/Security/Services/AuthenticationService.cs` — inject the publisher; publish after successful signup.
- `rip.ge.Domain/Security/Models/SignUpRequest.cs` — fields used to build the message (Email, UserName, Name).
- `rip.ge.Domain/Mail/Interfaces/IMailClient.cs`, `rip.ge.Domain/Mail/Models/Mail.cs`, `rip.ge.Infrastructure/Mail/Services/PlaceholderMailClient.cs` — the log-only side-effect pattern the worker's `WelcomeEmailHandler` mirrors.
- `rip.ge.Domain/Mail/Models/MailConfigurations.cs` — options POCO pattern.
- `rip.ge.Infrastructure/rip.ge.Infrastructure.csproj` — add `RabbitMQ.Client` package.
- `rip.ge.Api.Tests/rip.ge.Api.Tests.csproj` — add `Testcontainers.RabbitMq` + `RabbitMQ.Client` (test-only publishing).
- `rip.ge.Api.Tests/ApiWebApplicationFactory.cs`, `ControllerTestsBase.cs`, `Stubs/` — test harness conventions; must keep passing unchanged.
- `rip.ge.Api.Tests/Security/Controller/AuthenticationControllerTests.cs` — existing signup tests that must remain green.
- `Dockerfile` — add `COPY` for the new contracts csproj so `dotnet restore ./rip.ge.Api/` still works in the container image.
- `.app_config.yaml` — validation commands source (`build`, `test`, `syntax_check`).
- `rip.ge.Api/Middlewares/ExceptionHandlingMiddleware.cs` — existing middleware; untouched (health endpoint is mapped before it in Program.cs like other endpoints).

### New Files

- `rip.ge.Messaging.Contracts/rip.ge.Messaging.Contracts.csproj` — net9.0 class library, no dependencies.
- `rip.ge.Messaging.Contracts/Messages/UserRegisteredMessage.cs` — message contract record.
- `rip.ge.Messaging.Contracts/Topology/MessagingTopology.cs` — exchange/queue/routing-key constants (single source of truth).
- `rip.ge.Messaging.Contracts/Configuration/MessagingConfigurations.cs` — options POCO (Host, Port, Username, Password, VirtualHost, Exchange, RoutingKey, RetryQueueTtlSeconds, MaxRetries).
- `rip.ge.Domain/Messaging/Interfaces/IUserRegisteredMessagePublisher.cs` — `Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default)`.
- `rip.ge.Infrastructure/Messaging/Services/RabbitMqChannelProvider.cs` — lazily-created, auto-recovering RabbitMQ connection + channel holder.
- `rip.ge.Infrastructure/Messaging/Services/RabbitMqUserRegisteredMessagePublisher.cs` — producer implementation.
- `rip.ge.Api/Messaging/HealthChecks/RabbitMqHealthCheck.cs` — Api health check that pings the broker via the channel provider.
- `rip.ge.Messaging.Worker/rip.ge.Messaging.Worker.csproj` — `Microsoft.NET.Sdk.Worker`, net9.0, `<FrameworkReference Include="Microsoft.AspNetCore.App"/>`, `RabbitMQ.Client`, `Serilog.AspNetCore`.
- `rip.ge.Messaging.Worker/Program.cs` — WebApplication host: DI (options, idempotency store, handler, hosted consumer), Serilog, `MapHealthChecks("/health")`.
- `rip.ge.Messaging.Worker/appsettings.json` — `Messaging`, `Logging`, `Urls` (default `http://localhost:5270`).
- `rip.ge.Messaging.Worker/Messaging/MessagingTopologyInitializer.cs` — declares exchange/queues/bindings (idempotent, called on start + topology recovery).
- `rip.ge.Messaging.Worker/Consumers/UserRegisteredMessageConsumer.cs` — `BackgroundService` implementing the handler pseudo-code above.
- `rip.ge.Messaging.Worker/Consumers/RetryPolicy.cs` — `x-death` header parsing + max-retry decision.
- `rip.ge.Messaging.Worker/Consumers/IIdempotencyStore.cs` — `Task<bool> TryMarkAsync(Guid messageId, CancellationToken ct)`.
- `rip.ge.Messaging.Worker/Consumers/InMemoryIdempotencyStore.cs` — `ConcurrentDictionary` + TTL expiry (default 1 hour; configurable).
- `rip.ge.Messaging.Worker/Consumers/IUserRegisteredMessageHandler.cs` — handler abstraction.
- `rip.ge.Messaging.Worker/Consumers/WelcomeEmailHandler.cs` — log-only "welcome email" (mirrors `PlaceholderMailClient`).
- `rip.ge.Messaging.Worker/HealthChecks/RabbitMqHealthCheck.cs` — worker health check (connection open + consumer running).
- `rip.ge.Messaging.Worker/Dockerfile` — mirrors root `Dockerfile` but builds/publishes the worker.
- `rip.ge.Messaging.Worker.Tests/rip.ge.Messaging.Worker.Tests.csproj` — xUnit, `Testcontainers.RabbitMq`, `RabbitMQ.Client`.
- `rip.ge.Messaging.Worker.Tests/Idempotency/InMemoryIdempotencyStoreTests.cs`
- `rip.ge.Messaging.Worker.Tests/RetryPolicy/RetryPolicyTests.cs`
- `rip.ge.Messaging.Worker.Tests/Integration/UserRegisteredConsumerIntegrationTests.cs`
- `rip.ge.Api.Tests/Messaging/RabbitMqMessageProducerTests.cs`
- `rip.ge.Api.Tests/Messaging/AuthenticationServicePublishesUserRegisteredTests.cs`
- `docker-compose.yml` — RabbitMQ service (restores the missing Solution Item referenced by `rip.ge.sln`).
- `docs/messaging/README.md` — architecture + operations documentation (contracts, topology, retry/DLQ, idempotency, config, health checks, run instructions).

## Implementation Plan

### Phase 1: Foundation

Stand up the shared infrastructure pieces that both the API producer and the worker consumer depend on:

1. Create `rip.ge.Messaging.Contracts` (csproj, `UserRegisteredMessage`, `MessagingTopology`, `MessagingConfigurations`) and add it to `rip.ge.sln`.
2. Add `RabbitMQ.Client` (7.2.x) to `rip.ge.Api` and `rip.ge.Infrastructure`; add `ProjectReference` to Contracts from Api and Infrastructure.
3. Create `docker-compose.yml` (RabbitMQ `3-management`) restoring the sln Solution Item reference.
4. Add the `Messaging` configuration section to the Api's `appsettings*.json` files and a `MessagingConfigurations` binding in `ConfigurationsExtensions`.

### Phase 2: Core Implementation

1. Producer: `IUserRegisteredMessagePublisher` interface (Domain), `RabbitMqChannelProvider` + `RabbitMqUserRegisteredMessagePublisher` (Infrastructure), DI registration, publish hook in `AuthenticationService.SignUp`, Api `/health` endpoint with `RabbitMqHealthCheck`.
2. Worker service: create `rip.ge.Messaging.Worker` project (csproj, Program.cs, appsettings.json, topology initializer, `UserRegisteredMessageConsumer`, `RetryPolicy`, idempotency store, `WelcomeEmailHandler`, worker health check). Add to sln.
3. Worker Dockerfile + update root `Dockerfile` COPY lines for the new contracts project.

### Phase 3: Integration

1. Tests: `rip.ge.Messaging.Worker.Tests` (idempotency unit, retry-policy unit, consumer integration with Testcontainers.RabbitMq) and `rip.ge.Api.Tests` additions (producer integration test, signup-publishes-message unit test). Add Worker.Tests to sln.
2. Documentation: `docs/messaging/README.md`.
3. Full-solution build + test run; verify zero regressions in existing Api tests.

## Step by Step Tasks

IMPORTANT: Execute every step in order, top to bottom.

### 1. Create the `rip.ge.Messaging.Contracts` project
- `mkdir rip.ge.Messaging.Contracts` and create `rip.ge.Messaging.Contracts.csproj`:
  ```xml
  <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
          <TargetFramework>net9.0</TargetFramework>
          <ImplicitUsings>enable</ImplicitUsings>
          <Nullable>enable</Nullable>
      </PropertyGroup>
  </Project>
  ```
- Create `Messages/UserRegisteredMessage.cs` with the record from the Solution Statement (MessageId, UserId, Email, UserName, Name, OccurredAtUtc).
- Create `Topology/MessagingTopology.cs`:
  ```csharp
  public static class MessagingTopology
  {
      public const string ExchangeName = "rip.ge.messages";
      public const string RetryExchangeName = "rip.ge.messages.retry";
      public const string DeadLetterExchangeName = "rip.ge.messages.dlx";
      public const string MainQueueName = "rip.ge.messages";
      public const string RetryQueueName = "rip.ge.messages.retry";
      public const string DeadLetterQueueName = "rip.ge.messages.dlq";
      public const string RoutingKey = "user.registered";
      public const string RetryRoutingKey = "user.registered";
      public const string DeadLetterRoutingKey = "user.registered.dlq";
  }
  ```
- Create `Configuration/MessagingConfigurations.cs`:
  ```csharp
  public class MessagingConfigurations
  {
      public string Host { get; set; } = "localhost";
      public int Port { get; set; } = 5672;
      public string Username { get; set; } = "guest";
      public string Password { get; set; } = "guest";
      public string VirtualHost { get; set; } = "/";
      public string Exchange { get; set; } = MessagingTopology.ExchangeName;
      public string RoutingKey { get; set; } = MessagingTopology.RoutingKey;
      public int RetryQueueTtlSeconds { get; set; } = 30;
      public int MaxRetries { get; set; } = 3;
  }
  ```
- Add to the solution: `dotnet sln rip.ge.sln add rip.ge.Messaging.Contracts/rip.ge.Messaging.Contracts.csproj`.

### 2. Add broker dependencies to the API + Infrastructure projects
- Add `PackageReference RabbitMQ.Client` (7.2.x) to `rip.ge.Infrastructure/rip.ge.Infrastructure.csproj` and `rip.ge.Api/rip.ge.Api.csproj`.
- Add `ProjectReference ..\rip.ge.Messaging.Contracts\rip.ge.Messaging.Contracts.csproj` to `rip.ge.Infrastructure` and `rip.ge.Api` csproj files (Infrastructure needs it for the publisher impl; Api needs it for health check and config binding).
- Run `dotnet restore rip.ge.sln` to confirm resolution.

### 3. Create `docker-compose.yml` (restores the sln Solution Item)
- Create `docker-compose.yml` at the repo root:
  ```yaml
  services:
    rabbitmq:
      image: rabbitmq:3-management
      container_name: rip.ge-rabbitmq
      ports:
        - "5672:5672"
        - "15672:15672"
      environment:
        RABBITMQ_DEFAULT_USER: guest
        RABBITMQ_DEFAULT_PASS: guest
      healthcheck:
        test: ["CMD", "rabbitmq-diagnostics", "-q", "ping"]
        interval: 10s
        timeout: 5s
        retries: 5
  ```
- Verify: `docker compose config --quiet`.

### 4. Add the producer (Domain interface + Infrastructure implementation)
- Create `rip.ge.Domain/Messaging/Interfaces/IUserRegisteredMessagePublisher.cs`:
  ```csharp
  using rip.ge.Messaging.Contracts.Messages;
  namespace rip.ge.Domain.Messaging.Interfaces;
  public interface IUserRegisteredMessagePublisher
  {
      Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default);
  }
  ```
  (Add `ProjectReference ..\rip.ge.Messaging.Contracts\rip.ge.Messaging.Contracts.csproj` to `rip.ge.Domain/rip.ge.Domain.csproj`.)
- Create `rip.ge.Infrastructure/Messaging/Services/RabbitMqChannelProvider.cs` — an `IDisposable` singleton holding a lazy `ConnectionFactory` (`AutomaticRecoveryEnabled = true`, `TopologyRecoveryEnabled = true`) and a lazily-created `IConnection` + `IChannel`; `GetChannelAsync(CancellationToken)` returns the channel, creating/recovering the connection if needed.
- Create `rip.ge.Infrastructure/Messaging/Services/RabbitMqUserRegisteredMessagePublisher.cs` implementing `PublishAsync` exactly per the Solution Statement pseudo-code (persistent messages, JSON `application/json`, `MessageId` AMQP property, exceptions logged and swallowed so signup never fails).

### 5. Configure and wire the producer in the API
- `ConfigurationsExtensions.cs`: add `AddMessagingConfigurations` binding `builder.Configuration.GetSection("Messaging")` to `MessagingConfigurations`; call it from `AddConfigurations`.
- `ServicesExtensions.cs` (`AddServices`): `services.AddSingleton<RabbitMqChannelProvider>(); services.AddScoped<IUserRegisteredMessagePublisher, RabbitMqUserRegisteredMessagePublisher>();`
- `appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json`: add the `Messaging` section (Host/Port/Username/Password/VirtualHost/Exchange/RoutingKey/RetryQueueTtlSeconds/MaxRetries). Development uses `localhost:5672` guest/guest; Production keeps the same keys (values supplied via env at deploy time; do not hardcode secrets).
- `rip.ge.Api/Program.cs`: add `app.MapHealthChecks("/health");` (place it alongside the other endpoint mappings, before `UseMiddleware<ExceptionHandlingMiddleware>`), and register `services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");` near the other `AddServices` calls.
- Create `rip.ge.Api/Messaging/HealthChecks/RabbitMqHealthCheck.cs` (`IHealthCheck`) that resolves the `RabbitMqChannelProvider`, performs a broker ping (`channel.BasicPublishAsync` to `amq.rabbitmq.reply-to` or a temp-queue round trip — simplest reliable check is opening the connection and declaring the topology queue passively), and returns `Healthy`/`Unhealthy` with a description.

### 6. Hook publishing into the signup flow (preserve behavior)
- `rip.ge.Domain/Security/Services/AuthenticationService.cs`: inject `IUserRegisteredMessagePublisher` as a primary-constructor parameter (existing callers resolve via DI; update the unit test we add later).
- In `SignUp`, after `CreateUser` succeeds and `SendVerificationEmail` returns success, publish:
  ```csharp
  await userRegisteredMessagePublisher.PublishAsync(new UserRegisteredMessage(
      MessageId: Guid.NewGuid(),
      UserId: result.Value,
      Email: request.Email,
      UserName: request.UserName,
      Name: request.Name,
      OccurredAtUtc: DateTime.UtcNow));
  ```
- Do NOT change the controller, the `Result` shape, or any HTTP status code. Signup must return exactly what it returned before.

### 7. Create the `rip.ge.Messaging.Worker` project
- `mkdir rip.ge.Messaging.Worker`; create `rip.ge.Messaging.Worker.csproj`:
  ```xml
  <Project Sdk="Microsoft.NET.Sdk.Worker">
      <PropertyGroup>
          <TargetFramework>net9.0</TargetFramework>
          <Nullable>enable</Nullable>
          <ImplicitUsings>enable</ImplicitUsings>
          <UserSecretsId>dotnet-rip.ge.messaging-9E1A5D37-6C44-4F8C-8E4A-1B2F3C4D5E6F</UserSecretsId>
      </PropertyGroup>
      <ItemGroup>
          <FrameworkReference Include="Microsoft.AspNetCore.App"/>
      </ItemGroup>
      <ItemGroup>
          <PackageReference Include="RabbitMQ.Client" Version="7.2.2"/>
          <PackageReference Include="Serilog.AspNetCore" Version="9.0.0"/>
      </ItemGroup>
      <ItemGroup>
          <ProjectReference Include="..\rip.ge.Messaging.Contracts\rip.ge.Messaging.Contracts.csproj"/>
      </ItemGroup>
  </Project>
  ```
  (Adjust the RabbitMQ.Client version to the latest 7.x that restores.)
- `Program.cs`: `WebApplication.CreateBuilder(args)`; Serilog (console, `WriteTo.Console()`); register `MessagingConfigurations` from the `Messaging` section; register `IIdempotencyStore` singleton (`InMemoryIdempotencyStore`), `IUserRegisteredMessageHandler` scoped (`WelcomeEmailHandler`), `RabbitMqChannelProvider` singleton; `AddHostedService<UserRegisteredMessageConsumer>`; `AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq")`; `app.MapHealthChecks("/health")`; `app.Run()`.
- `appsettings.json`: `Logging` (Information), `Messaging` (same keys as the Api), `Urls: http://localhost:5270`.
- Add to the solution: `dotnet sln rip.ge.sln add rip.ge.Messaging.Worker/rip.ge.Messaging.Worker.csproj`.

### 8. Implement the consumer pipeline
- `Messaging/MessagingTopologyInitializer.cs`: declare (idempotently, durable) the three exchanges and three queues with the arguments and bindings from the Message topology table; wire the retry queue's `x-message-ttl` from `MessagingConfigurations.RetryQueueTtlSeconds` and `x-dead-letter-*` to `rip.ge.messages` / `user.registered`.
- `Consumers/RetryPolicy.cs`: parse `BasicProperties.Headers["x-death"]` (array of tables), sum `count` for entries whose `queue` equals the main queue name, and return `count < MaxRetries` from `ShouldRetry`.
- `Consumers/IIdempotencyStore.cs` + `Consumers/InMemoryIdempotencyStore.cs`: `TryMarkAsync` uses `TryAdd` on a `ConcurrentDictionary<Guid, DateTimeOffset>` and removes expired entries on access (TTL = 1 hour, configurable via options if desired).
- `Consumers/IUserRegisteredMessageHandler.cs` + `Consumers/WelcomeEmailHandler.cs`: `HandleAsync` builds a welcome `Mail` and logs it exactly in the style of `PlaceholderMailClient` (log-only; no real send). Throw a transient exception when the simulated send fails (for retry demonstration/tests).
- `Consumers/UserRegisteredMessageConsumer.cs`: `BackgroundService`. On start, create channel via `RabbitMqChannelProvider`, run `MessagingTopologyInitializer`, `BasicConsumeAsync` on the main queue with `autoAck: false`, `PrefetchCount` = 1; execute the OnMessage pipeline from the Solution Statement (deserialize → poison check → idempotency → handle → ack / reject / DLQ); rethrow transient errors so RabbitMQ's auto-recovery redelivers; log each decision at Information/Warning with message id. Dispose the channel on stop.

### 9. Create the worker Dockerfile + update the root Dockerfile
- `rip.ge.Messaging.Worker/Dockerfile`: mirror the root `Dockerfile` (copy `rip.ge.Messaging.Worker/*.csproj`, `rip.ge.Messaging.Contracts/*.csproj`, `dotnet restore`, `dotnet publish ./rip.ge.Messaging.Worker/`, `EXPOSE 80`, `ENTRYPOINT ["dotnet", "rip.ge.Messaging.Worker.dll"]`).
- Root `Dockerfile`: add `COPY ./rip.ge.Messaging.Contracts/*.csproj ./rip.ge.Messaging.Contracts/` before `dotnet restore ./rip.ge.Api/` (the Api now references the Contracts project).

### 10. Create `rip.ge.Messaging.Worker.Tests`
- Create the csproj (xUnit pattern copied from `rip.ge.Api.Tests/rip.ge.Api.Tests.csproj`, adding `Testcontainers.RabbitMq` 4.5.0 and `RabbitMQ.Client`); reference `rip.ge.Messaging.Worker` and `rip.ge.Messaging.Contracts`. Add `dotnet sln rip.ge.sln add ...`.
- `Idempotency/InMemoryIdempotencyStoreTests.cs` — unit tests: first mark returns true and second returns false; expiry removes stale entries.
- `RetryPolicy/RetryPolicyTests.cs` — unit tests: no `x-death` header → retry allowed; count below `MaxRetries` → retry allowed; count equal to `MaxRetries` → no retry (route to DLQ).
- `Integration/UserRegisteredConsumerIntegrationTests.cs` (Testcontainers.RabbitMq): start broker, declare topology, publish a `UserRegisteredMessage`, run the consumer, assert the message is processed exactly once; publish the same `MessageId` again and assert it is NOT processed a second time (idempotency); publish a malformed payload and assert it lands on `rip.ge.messages.dlq`.

### 11. Add API-side messaging tests (in `rip.ge.Api.Tests`)
- Add `Testcontainers.RabbitMq` 4.5.0 + `RabbitMQ.Client` to `rip.ge.Api.Tests.csproj`.
- `Messaging/RabbitMqMessageProducerTests.cs` — integration: start `RabbitMqContainer`, build a `RabbitMqChannelProvider` pointed at it, publish via `RabbitMqUserRegisteredMessagePublisher`, then consume from the queue with a test channel and assert the deserialized `UserRegisteredMessage` matches the published values (routing key `user.registered`).
- `Messaging/AuthenticationServicePublishesUserRegisteredTests.cs` — unit test using stubs (create `Stubs/UserRegisteredMessagePublisherStub.cs` capturing published messages): stub `IUserRepository` (CreateUser → `Result<Guid>`, SendVerificationEmail path uses `FindUserById`/`GenerateEmailVerificationToken`), `ILoginTokenGenerator`, `IVerificationTokenSender`; call `AuthenticationService.SignUp`; assert one `UserRegisteredMessage` was published with the correct UserId/Email/UserName/Name and non-empty MessageId. Verify the existing signup success result is unchanged.

### 12. Write the documentation
- Create `docs/messaging/README.md` covering: architecture diagram (API → RabbitMQ → Worker), message contract, producer/consumer responsibilities, the topology table (exchange/queue/routing keys), retry behavior (TTL + `x-death` + `MaxRetries`), dead-letter handling (DLQ parking + operational guidance), idempotency design + durability caveat of the in-memory store (and the Redis/DB extension point), configuration reference for both apps, health check endpoints (`/health` on Api and Worker), logging conventions, and local run instructions (`docker compose up -d rabbitmq`, `dotnet run --project rip.ge.Api`, `dotnet run --project rip.ge.Messaging.Worker`).

### 13. Validate the work
- Run the Validation Commands below and confirm zero errors/regressions.
- Confirm `dotnet sln rip.ge.sln list` shows the three new projects plus the existing five.

## Testing Strategy

### Unit Tests
- `InMemoryIdempotencyStoreTests`: dedupe + TTL expiry behavior.
- `RetryPolicyTests`: `x-death` parsing and max-retry decision boundaries.
- `AuthenticationServicePublishesUserRegisteredTests`: signup publishes exactly one `UserRegisteredMessage` with correct fields; signup still returns `Result.Success`.
- Existing `rip.ge.Api.Tests` must remain green unchanged (signup HTTP behavior preserved).

### Integration Tests
- `RabbitMqMessageProducerTests` (Api.Tests): published message is delivered with the right routing key, AMQP `MessageId`, and deserializable JSON body.
- `UserRegisteredConsumerIntegrationTests` (Worker.Tests): end-to-end consume, duplicate `MessageId` skipped (idempotency), malformed payload parked on the DLQ.

### Edge Cases
- Broker down during signup → publish logged as error, signup still returns 201 (existing behavior).
- Malformed/poison message → routed directly to DLQ (no retry loop).
- Transient handler failure → message retried after TTL, not lost.
- Retry count reaches `MaxRetries` → message parked on DLQ, original acked (no redelivery storm).
- Duplicate delivery (same `MessageId`) → processed once; duplicates acked and skipped.
- Broker restart while consuming → auto-recovery reconnects, topology re-declared, messages preserved (durable queues).
- Empty queue at worker startup → consumer idles without error.
- Invalid/missing `Messaging` config → validation on bind; worker logs startup error and health reports `Unhealthy` (no silent crash of the Api).

## Acceptance Criteria

1. Three new projects (`rip.ge.Messaging.Contracts`, `rip.ge.Messaging.Worker`, `rip.ge.Messaging.Worker.Tests`) are in `rip.ge.sln` in the same repo; no new repository, solution, or worktree is created.
2. `rip.ge.Api` publishes a `UserRegisteredMessage` after successful signup via RabbitMQ; the signup endpoint's HTTP behavior (status codes, response body) is unchanged and existing tests pass.
3. `rip.ge.Messaging.Worker` is an independent service that consumes messages asynchronously and performs the "welcome email" log-only side effect.
4. The topology is explicitly defined and implemented (exchange/queues/routing keys from the Message topology table).
5. Retry behavior and dead-letter handling are implemented and covered by tests: transient failures retry up to `MaxRetries` (3) with TTL backoff; permanently failed/poison messages land on `rip.ge.messages.dlq`.
6. Idempotency is implemented: messages with a repeated `MessageId` are processed at most once and duplicates are acked.
7. Configuration lives in the `Messaging` section of each app's `appsettings*.json` + options binding; no hardcoded secrets.
8. Serilog logging covers publish, consume, retry, DLQ, and idempotency decisions.
9. Health checks: Api `/health` and Worker `/health` report RabbitMQ connectivity (and consumer state) via `MapHealthChecks`.
10. Tests exist in both `rip.ge.Api.Tests` and `rip.ge.Messaging.Worker.Tests` covering producer, signup-publish, consumer end-to-end, idempotency, retry, and DLQ behavior.
11. `docker-compose.yml` (restored Solution Item) runs RabbitMQ; the root Dockerfile and the new Worker Dockerfile build the container images.
12. Documentation at `docs/messaging/README.md` covers contracts, topology, retry/DLQ, idempotency, config, health checks, and run instructions.

## Validation Commands

Execute every command to validate the work is complete with zero regressions. (Commands come from `.app_config.yaml` where available.)

```bash
dotnet build rip.ge.sln
dotnet test rip.ge.Api.Tests/rip.ge.Api.Tests.csproj
dotnet test rip.ge.Messaging.Worker.Tests/rip.ge.Messaging.Worker.Tests.csproj
dotnet build --no-restore rip.ge.sln
docker compose config --quiet
```

Every command must execute without errors. Also confirm `dotnet sln rip.ge.sln list` includes all eight projects (existing five + three new).

> Note: `dotnet test` requires the .NET 9 runtime and a running Docker daemon (Testcontainers). The current machine has SDK 10 but no net9 runtime and Docker is stopped; install the .NET 9 runtime and start Docker before running the test commands. Build-only commands work as-is.

## Notes

- **Outbox caveat (documented, not implemented)**: publishing is best-effort (failure is logged, not retried) to preserve the existing signup behavior. The README should note that a production deployment would wrap publish in an outbox pattern.
- **Idempotency durability**: `InMemoryIdempotencyStore` dedupes within a process and a TTL window. The README documents the extension point (Redis/DB) for multi-instance deployments; this is out of scope for the task.
- **Ports**: RabbitMQ 5672 (AMQP) / 15672 (management UI); Worker health endpoint `http://localhost:5270`; Api health endpoint on the existing backend port (5000/9170 per env).
- **No E2E test file** is required: `.app_config.yaml` reports `has_web_ui: false` and the task is backend-only.
- Do not modify `.app_config.yaml`; if desired, a future enhancement could add a `start_backend_worker` entry, but it is out of scope here.
- The `Test/` directory is a leftover scaffold (duplicate `Test.sln`); leave it untouched.
