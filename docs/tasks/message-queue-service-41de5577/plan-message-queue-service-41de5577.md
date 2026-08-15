# feature: Message Queue Service

## Metadata
adw_id: `41de5577`
document_description: `Create a new independent service project inside the existing solution. The new project must be added to the existing solution file and stored in the same repository. The existing application must communicate with the new service asynchronously through a message queue. Define the message contracts, producer and consumer responsibilities, queue/topic names, retry behavior, dead-letter handling, idempotency, configuration, logging, health checks, tests, and documentation. Preserve the existing application's behavior and follow the project's existing language, framework, naming, and folder conventions.`

## Description
The task asks for a new, independently deployable .NET service inside the existing `rip.ge.sln` solution (same repo, no new repository or worktree). The existing ASP.NET Core API (`rip.ge.Api`) must hand work off to this new service asynchronously via a message queue, not via a synchronous HTTP call. Everything around the queue must be explicitly defined and implemented: message contracts, producer/consumer responsibilities, queue/exchange naming, retry behavior, dead-letter handling, idempotency, configuration, structured logging, health checks, automated tests, and documentation. Existing behavior of `rip.ge.Api` must be preserved.

The repo is a .NET 9 solution (`rip.ge.sln`) with layered projects: `rip.ge.Api` (API/controllers), `rip.ge.Domain` (domain services, pure), `rip.ge.Infrastructure` (EF Core, Identity, Evolve SQL migrations, mail), `rip.ge.Errors` (Result/Error pattern), and `rip.ge.Api.Tests` (xUnit + Testcontainers.PostgreSql). A separate `Test/` folder is a read-only reference copy of the same architecture and must NOT be modified.

## Objective
When this plan is complete:
- A new independent service project `rip.ge.MessageWorker` exists, is added to `rip.ge.sln`, and is stored in this repository.
- A new shared library `rip.ge.MessageContracts`... (note: the shared library is named `rip.ge.Messaging`, see Solution Statement) defines the message contract, envelope, serialization, topology (exchange/queue/routing keys/DLX/DLQ), publisher, consumer infrastructure, retry policy, and RabbitMQ health check.
- `rip.ge.Api` publishes a `UserRegistered` message after a successful sign-up. Sign-up behavior (HTTP status codes, existing tests) is unchanged; a broker failure never breaks sign-up.
- `rip.ge.MessageWorker` consumes `UserRegistered`, enforces idempotency (exactly-once effect per message), retries transient failures with backoff, and routes permanently failed messages to a dead-letter queue.
- Health checks, configuration, structured logging, automated tests, a `docker-compose.yml` for local infra, and a documentation file are all in place.

## Problem Statement
The application has no mechanism for asynchronous, decoupled work between components. Today all processing happens synchronously inside `rip.ge.Api` (controllers calling `rip.ge.Domain` services). There is no independent service, no message contracts, no queue topology, no retry/DLQ semantics, no idempotency guarantees, and no way to add background processing without blocking the request path. The task requires building that async boundary from scratch while keeping the existing app fully functional.

## Solution Statement
Introduce a RabbitMQ-based messaging boundary:

1. **`rip.ge.Messaging`** — a shared net9.0 class library (the "message contracts + infrastructure" layer) containing:
   - `Contracts/UserRegistered.cs` — the message contract.
   - `Envelope/MessageEnvelope.cs` — envelope wrapping every payload with `MessageId`, `MessageType`, `OccurredOn`, and serialized payload (message id enables idempotency).
   - `Serialization/MessageSerializer.cs` — System.Text.Json serialize/deserialize helpers (camelCase, fixed options, envelope round-trip).
   - `Topology/QueueNames.cs` + `Topology/MessageQueueTopology.cs` — all exchange/queue/routing-key/DLX/DLQ names as constants plus idempotent topology declaration.
   - `Connection/MessageQueueConnection.cs` — singleton managing a lazy, auto-recovering `IConnection` (RabbitMQ.Client 7.x).
   - `Publishing/IMessageBusPublisher.cs` + `Publishing/RabbitMqMessagePublisher.cs` — producer (serialize envelope, publish persistent messages with `MessageId` property).
   - `Consuming/IMessageHandler.cs`, `Consuming/MessageQueueConsumer.cs`, `Consuming/MessageDeliveryPolicy.cs` — consumer infrastructure: background consume loop, manual ack, prefetch, typed handler dispatch, retry counting via the `x-death` header, DLQ routing, reconnect loop.
   - `Consuming/IProcessedMessageStore.cs` — idempotency store contract (implemented by the worker on top of PostgreSQL).
   - `Health/MessageQueueHealthCheck.cs` — `IHealthCheck` that pings the broker.
   - `DependencyInjection/MessageQueueServiceCollectionExtensions.cs` — DI registration.

2. **`rip.ge.MessageWorker`** — a new independent service (Microsoft.NET.Sdk.Worker + `FrameworkReference Microsoft.AspNetCore.App`, hosted with `WebApplication` exactly like `rip.ge.Api/Program.cs`). It:
   - Runs `MessageQueueConsumer` as a hosted `BackgroundService`.
   - Implements `IProcessedMessageStore` with EF Core + Npgsql + Evolve migrations (same data-access pattern as `rip.ge.Infrastructure`), using its own database `rip.ge.worker`.
   - Implements `UserRegisteredMessageHandler` which writes a `RegisteredUser` projection row + a `ProcessedMessage` dedup row atomically in one transaction, making repeated delivery a no-op (idempotency).
   - Exposes health endpoints via `MapHealthChecks("/health")` with a RabbitMQ check and a worker-DB check.
   - Ships its own `appsettings*.json`, `launchSettings.json`, and `Dockerfile` (mirroring the Api's Dockerfile).

3. **Producer integration in `rip.ge.Api`** — after a successful `POST /api/authentication/signup`, publish `UserRegistered` (fire-and-forget with try/catch + structured logging so the broker being down never changes sign-up behavior). Requires `AuthenticationService.SignUp` to return `Result<Guid>` (user id) instead of `Result` so the message carries the id — a small, behavior-preserving signature change. The `ApiWebApplicationFactory` test host replaces the real publisher with a stub (following the existing `VerificationTokenSenderStub` pattern) so existing tests keep passing without a broker.

4. **Local infra + docs** — a root `docker-compose.yml` (the solution file already references this exact path as a Solution Item) providing `postgres` and `rabbitmq:3-management`, an init SQL script that creates the worker database, and `docs/messaging/README.md` documenting contracts, topology, retry/DLQ, idempotency, config, logging, health checks, and how to run/test locally.

Technology choices follow the repo: .NET 9, kebab-case folder/namespace style (`rip.ge.*`), `IOptions<T>` + appsettings sections, `ILogger<T>` structured logging (Serilog is referenced but not wired in the Api, so plain `ILogger<T>` is used consistently), `Result`/`Error` only where the API layer needs it (messaging uses exceptions internally, which is idiomatic for consumers). RabbitMQ raw client (not MassTransit) is chosen so retry/DLQ/idempotency are explicit, testable, and match the codebase's minimal explicit style.

## Code Patterns to Follow
Reference implementations:
- `rip.ge.Infrastructure/Mail/Services/PlaceholderMailClient.cs` — service implementation taking `ILogger<T>` + `IOptions<T>`; the model for `RabbitMqMessagePublisher`.
- `rip.ge.Api/Security/SecurityExtensions.cs`, `rip.ge.Api/ServiceRegistration/ConfigurationsExtensions.cs`, `rip.ge.Api/ServiceRegistration/ServicesExtensions.cs` — DI registration pattern (extension methods, `IOptions<T>` binding from appsettings sections). Replicate this shape for `MessageQueueConfigurations`.
- `rip.ge.Infrastructure/ApplicationDbContext.cs` + `rip.ge.Infrastructure/Migrations/V1___IdentityModelSchema.sql` + `rip.ge.Api/Program.cs` — EF Core DbContext, `UseSnakeCaseNamingConvention`, Evolve migration with `IsEraseDisabled = true` and `Migrations` copied to output. The worker mirrors this for its own DbContext.
- `rip.ge.Api/Program.cs` — WebApplication bootstrap pattern (the Api project itself is `Microsoft.NET.Sdk.Worker` hosting a `WebApplication`); the worker follows the identical structure and adds `MapHealthChecks("/health")`.
- `rip.ge.Api.Tests/ApiWebApplicationFactory.cs` + `rip.ge.Api.Tests/Stubs/VerificationTokenSenderStub.cs` — Testcontainers.PostgreSql factory + DI stub replacement; the model for stubbing `IMessageBusPublisher` in Api tests.
- `rip.ge.Errors/Error.cs`, `Result.cs`, `ResultExtensions.cs` — Result/Error pattern used in the Api controller layer.
- `Dockerfile` (repo root) — multi-stage build pattern for the new worker Dockerfile.
- Naming/namespace convention: `rip.ge.*`, PascalCase types, kebab-case feature folders (e.g. `rip.ge.Api/Security/...`). The `Test/` directory is a reference copy — never modify it.

## Relevant Files
- `rip.ge.sln` — add the three new projects (`rip.ge.Messaging`, `rip.ge.MessageWorker`, `rip.ge.MessageWorker.Tests`) via `dotnet sln add`.
- `.app_config.yaml` — app configuration; provides `commands.build`/`test`/`syntax_check` used in Validation Commands. Also documents that the .NET 9 runtime must be installed for `dotnet test` to run (only net8/net10 runtimes are currently installed; `dotnet build` already works via the SDK 10 targeting packs).
- `rip.ge.Api/Program.cs` — add `builder.Services.AddServices(builder.Configuration)` signature change; the worker's Program mirrors this file.
- `rip.ge.Api/ServiceRegistration/ConfigurationsExtensions.cs` — add `AddMessageQueueConfigurations` (bind `MessageQueue` section).
- `rip.ge.Api/ServiceRegistration/ServicesExtensions.cs` — add `services.AddMessageQueue()`; thread `IConfiguration` through `AddServices`.
- `rip.ge.Api/Security/Controllers/AuthenticationController.cs` — publish `UserRegistered` after successful sign-up.
- `rip.ge.Api/Security/Models/Requests/SignUpRequest.cs` — unchanged; used to build the contract.
- `rip.ge.Domain/Security/Services/AuthenticationService.cs` — `SignUp` return type changes `Result` → `Result<Guid>` (behavior preserved).
- `rip.ge.Api/appsettings.Development.json` — add `"MessageQueue"` section for the producer.
- `rip.ge.Api.Tests/ApiWebApplicationFactory.cs` — replace `IMessageBusPublisher` with a stub.
- `rip.ge.Api.Tests/Stubs/VerificationTokenSenderStub.cs` — pattern for the new `MessageBusPublisherStub`.
- `rip.ge.Api.Tests/Security/Controller/AuthenticationControllerTests.cs` — add a test asserting sign-up publishes the contract.
- `rip.ge.Infrastructure/rip.ge.Infrastructure.csproj` — package versions to reuse (Npgsql 9.0.3, Npgsql.EntityFrameworkCore.PostgreSQL 9.0.4, EFCore.NamingConventions 9.0.0, Evolve 3.2.0).
- `rip.ge.Api.Tests/rip.ge.Api.Tests.csproj` — Testcontainers.PostgreSql 4.5.0 version to align with in the new test project.
- `Dockerfile` — pattern for `rip.ge.MessageWorker/Dockerfile`.
- `rip.ge.Api/Properties/launchSettings.json` — pattern for the worker's `launchSettings.json`.

### New Files
- `rip.ge.Messaging/rip.ge.Messaging.csproj`
- `rip.ge.Messaging/Configuration/MessageQueueConfigurations.cs`
- `rip.ge.Messaging/Contracts/UserRegistered.cs`
- `rip.ge.Messaging/Envelope/MessageEnvelope.cs`
- `rip.ge.Messaging/MessageTypes.cs`
- `rip.ge.Messaging/Serialization/MessageSerializer.cs`
- `rip.ge.Messaging/Topology/QueueNames.cs`
- `rip.ge.Messaging/Topology/MessageQueueTopology.cs`
- `rip.ge.Messaging/Connection/MessageQueueConnection.cs`
- `rip.ge.Messaging/Publishing/IMessageBusPublisher.cs`
- `rip.ge.Messaging/Publishing/RabbitMqMessagePublisher.cs`
- `rip.ge.Messaging/Consuming/IMessageHandler.cs`
- `rip.ge.Messaging/Consuming/IProcessedMessageStore.cs`
- `rip.ge.Messaging/Consuming/MessageDeliveryPolicy.cs`
- `rip.ge.Messaging/Consuming/MessageQueueConsumer.cs`
- `rip.ge.Messaging/Health/MessageQueueHealthCheck.cs`
- `rip.ge.Messaging/DependencyInjection/MessageQueueServiceCollectionExtensions.cs`
- `rip.ge.MessageWorker/rip.ge.MessageWorker.csproj`
- `rip.ge.MessageWorker/Program.cs`
- `rip.ge.MessageWorker/Properties/launchSettings.json`
- `rip.ge.MessageWorker/appsettings.json`
- `rip.ge.MessageWorker/appsettings.Development.json`
- `rip.ge.MessageWorker/Dockerfile`
- `rip.ge.MessageWorker/Data/ProcessedMessageDbContext.cs`
- `rip.ge.MessageWorker/Data/Entities/ProcessedMessage.cs`
- `rip.ge.MessageWorker/Data/Entities/RegisteredUser.cs`
- `rip.ge.MessageWorker/Data/ProcessedMessageStore.cs`
- `rip.ge.MessageWorker/Handlers/UserRegisteredMessageHandler.cs`
- `rip.ge.MessageWorker/Health/ProcessedMessageDbContextHealthCheck.cs`
- `rip.ge.MessageWorker/ServiceRegistration/ConfigurationsExtensions.cs`
- `rip.ge.MessageWorker/ServiceRegistration/ServicesExtensions.cs`
- `rip.ge.MessageWorker/Migrations/V1___Create_Worker_Schema.sql`
- `rip.ge.MessageWorker.Tests/rip.ge.MessageWorker.Tests.csproj`
- `rip.ge.MessageWorker.Tests/MessageSerializerTests.cs`
- `rip.ge.MessageWorker.Tests/MessageDeliveryPolicyTests.cs`
- `rip.ge.MessageWorker.Tests/RoundTrip/MessageQueueTestContainers.cs`
- `rip.ge.MessageWorker.Tests/RoundTrip/UserRegisteredRoundTripTests.cs`
- `rip.ge.Api.Tests/Stubs/MessageBusPublisherStub.cs`
- `docker-compose.yml` (repo root — the solution file already lists this path under Solution Items)
- `docker/postgres-init/001-create-worker-db.sql`
- `docs/messaging/README.md`

> Note: this is a backend-only change (`has_web_ui: false`); no UI/E2E test file is required. The feature is validated with unit + integration tests.

## Implementation Plan

### Phase 1: Foundation
1. Install the .NET 9 runtime so `dotnet test` can execute net9.0 test hosts (build already works). Only runtimes 8.0.24 and 10.0.10 are installed.
2. Scaffold the three new projects (`rip.ge.Messaging`, `rip.ge.MessageWorker`, `rip.ge.MessageWorker.Tests`) with `dotnet new`, remove template boilerplate, and add them to `rip.ge.sln`.
3. Add package references, then verify `dotnet build rip.ge.sln` succeeds with the new empty projects before writing any feature code.

### Phase 2: Core Implementation
1. Build `rip.ge.Messaging`: contract, envelope, serializer, topology constants + declaration, connection singleton, publisher, consumer infrastructure (dispatch, retry policy, ack/nack, DLQ routing, reconnect loop), idempotency store interface, health check, DI extension.
2. Build `rip.ge.MessageWorker`: WebApplication bootstrap mirroring the Api, DbContext + entities + Evolve migration, `ProcessedMessageStore`, `UserRegisteredMessageHandler`, hosted consumer, health checks, configs, appsettings, launch settings, Dockerfile.
3. Integrate the producer into `rip.ge.Api`: domain signature change, controller publish, DI registration, appsettings section, Dockerfile untouched (Api Dockerfile only builds the Api project; the new worker has its own Dockerfile).
4. Add local infrastructure: root `docker-compose.yml` (postgres + rabbitmq), worker-db init SQL.

### Phase 3: Integration & Quality
1. Stub `IMessageBusPublisher` in `rip.ge.Api.Tests` and add the sign-up-publishes-message test; keep all existing Api tests green without a broker.
2. Write `rip.ge.MessageWorker.Tests`: serializer round-trips, delivery-policy/retry-count logic, idempotency, and a full producer→queue→consumer round trip plus DLQ behavior using Testcontainers RabbitMQ + PostgreSQL.
3. Write `docs/messaging/README.md` documenting the entire contract/topology/retry/DLQ/idempotency/config/logging/health/test surface.
4. Run the full Validation Commands and fix any failures.

## Step by Step Tasks
IMPORTANT: Execute every step in order, top to bottom.

### 1. Install .NET 9 Runtime
- Verify the runtime is missing: `dotnet --list-runtimes` (only `Microsoft.NETCore.App 8.0.24` and `10.0.10` present; `dotnet test` currently aborts with "You must install or update .NET to run this application").
- Install the .NET 9 runtime from the official script:
  `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 9.0 --runtime dotnet --install-dir /usr/local/share/dotnet`
  (If the script refuses the shared location, run the same command without `--install-dir` and export the resulting `DOTNET_ROOT` + `PATH` for the session.)
- Verify: `dotnet --list-runtimes` now includes `Microsoft.NETCore.App 9.0.x`.

### 2. Scaffold `rip.ge.Messaging`
- Create the project: `dotnet new classlib -n rip.ge.Messaging -o rip.ge.Messaging -f net9.0`
- Delete the generated `Class1.cs`.
- Add to the solution: `dotnet sln rip.ge.sln add rip.ge.Messaging/rip.ge.Messaging.csproj`
- Add the broker client: `dotnet add rip.ge.Messaging/rip.ge.Messaging.csproj package RabbitMQ.Client --version 7.2.2`
- In the csproj, ensure `<ImplicitUsings>enable</ImplicitUsings>` and `<Nullable>enable</Nullable>`, and add `<PackageReference Include="Microsoft.Extensions.Options" Version="9.0.5"/>` and `<PackageReference Include="Microsoft.Extensions.Diagnostics.HealthChecks" Version="9.0.5"/>` (options/DI types are in `Microsoft.Extensions.*`; add the `Microsoft.Extensions.Hosting.Abstractions` if needed for `BackgroundService`).
- Build to confirm: `dotnet build rip.ge.Messaging/rip.ge.Messaging.csproj`

### 3. Define Contracts, Envelope, and Message Types
- `Contracts/UserRegistered.cs`:
  ```csharp
  namespace rip.ge.Messaging.Contracts;

  public record UserRegistered(
      Guid UserId,
      string UserName,
      string Email,
      string Name,
      DateTimeOffset OccurredOn);
  ```
- `MessageTypes.cs`:
  ```csharp
  namespace rip.ge.Messaging;

  public static class MessageTypes
  {
      public const string UserRegistered = "rip.ge.UserRegistered";
  }
  ```
- `Envelope/MessageEnvelope.cs`:
  ```csharp
  using System.Text.Json;
  namespace rip.ge.Messaging.Envelope;

  public sealed record MessageEnvelope(
      Guid MessageId,
      string MessageType,
      DateTimeOffset OccurredOn,
      JsonElement Payload)
  {
      public T? GetPayload<T>() => Payload.Deserialize<T>(MessageSerializer.Options);
  }
  ```
  (JSON `JsonElement` keeps the envelope independent of any single contract; `GetPayload<T>` does the typed decode.)

### 4. Serialization
- `Serialization/MessageSerializer.cs` — a `static` class exposing `JsonSerializerOptions Options` (camelCase, `DefaultIgnoreCondition` unset so no fields are dropped) and:
  - `static byte[] Serialize(MessageEnvelope envelope)`
  - `static MessageEnvelope? Deserialize(ReadOnlyMemory<byte> body)`
  - `static MessageEnvelope Wrap<T>(T message, string messageType)` — builds the envelope with `Guid.NewGuid()`, `DateTimeOffset.UtcNow`, and the serialized payload as `JsonElement`.
- Keep the same options object everywhere so contract casing is stable.

### 5. Queue Topology Constants
- `Topology/QueueNames.cs`:
  ```csharp
  public static class QueueNames
  {
      public const string EventsExchange = "rip.ge.events";           // topic, durable
      public const string DeadLetterExchange = "rip.ge.dlx";          // direct, durable
      public const string UserRegisteredQueue = "rip.ge.user.registered";
      public const string UserRegisteredDeadLetterQueue = "rip.ge.user.registered.dlq";
      public const string UserRegisteredRoutingKey = "user.registered";
  }
  ```
- `Topology/MessageQueueTopology.cs` — `static async Task DeclareAsync(IChannel channel, ...)` performing idempotent declarations:
  - exchange `rip.ge.events` type `topic`, durable
  - exchange `rip.ge.dlx` type `direct`, durable
  - queue `rip.ge.user.registered` durable, with arguments `x-dead-letter-exchange = rip.ge.dlx` and `x-dead-letter-routing-key = rip.ge.user.registered.dlq`
  - queue `rip.ge.user.registered.dlq` durable
  - bindings: `user.registered` queue ← routing key `user.registered` on `rip.ge.events`; DLQ ← routing key `rip.ge.user.registered.dlq` on `rip.ge.dlx`

### 6. Configuration Model
- `Configuration/MessageQueueConfigurations.cs`:
  ```csharp
  public class MessageQueueConfigurations
  {
      public string Host { get; set; } = "localhost";
      public int Port { get; set; } = 5672;
      public string VirtualHost { get; set; } = "/";
      public string UserName { get; set; } = "guest";
      public string Password { get; set; } = "guest";
      public string ExchangeName { get; set; } = QueueNames.EventsExchange;
      public string DeadLetterExchangeName { get; set; } = QueueNames.DeadLetterExchange;
      public string QueueName { get; set; } = QueueNames.UserRegisteredQueue;
      public string DeadLetterQueueName { get; set; } = QueueNames.UserRegisteredDeadLetterQueue;
      public string RoutingKey { get; set; } = QueueNames.UserRegisteredRoutingKey;
      public int MaxRetryCount { get; set; } = 3;
      public int RetryBackoffMilliseconds { get; set; } = 1000;
      public ushort PrefetchCount { get; set; } = 10;
      public int ConnectionTimeoutSeconds { get; set; } = 10;
      public int RequestedHeartbeatSeconds { get; set; } = 30;
  }
  ```

### 7. Connection Singleton
- `Connection/MessageQueueConnection.cs` — `sealed class MessageQueueConnection(IOptions<MessageQueueConfigurations>) : IAsyncDisposable`:
  - Lazily creates a RabbitMQ.Client 7.x `IConnection` with `CreateConnectionAsync()` on first use; set `ConnectionTimeout`, `RequestedHeartbeat`, `AutomaticRecoveryEnabled = true` (default in 7.x), `NetworkRecoveryInterval`, `VirtualHost/UserName/Password/Host/Port` from config.
  - `Task<IConnection> GetConnectionAsync(CancellationToken)` — returns the (auto-recovering) connection.
  - `Task<IChannel> CreateChannelAsync(CancellationToken)` — convenience returning `await connection.CreateChannelAsync(...)` (channels are not thread-safe, so each publish/consume call creates its own channel).
  - `DisposeAsync` disposes the connection.

### 8. Producer
- `Publishing/IMessageBusPublisher.cs`:
  ```csharp
  public interface IMessageBusPublisher
  {
      Task PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull;
  }
  ```
- `Publishing/RabbitMqMessagePublisher.cs` (`ILogger<T>`, `MessageQueueConnection`, `IOptions<MessageQueueConfigurations>`):
  - `PublishAsync<T>` → `MessageSerializer.Wrap(message, MessageTypes.UserRegistered)` → `await topology.DeclareAsync(channel)` → build `BasicProperties { ContentType = "application/json", DeliveryMode = DeliveryModes.Persistent, MessageId = envelope.MessageId.ToString(), Type = envelope.MessageType, Timestamp = new AmqpTimestamp(occurredOnUtcSeconds) }` → `channel.BasicPublishAsync(exchange, routingKey, mandatory: false, properties, body)`.
  - Log `logger.LogInformation("Publishing {MessageType} message {MessageId}", ...)` before and on success; log warning on retry; do NOT swallow exceptions — the Api caller wraps the publish in try/catch (see step 17).

### 9. Consumer Infrastructure
- `Consuming/IMessageHandler.cs`:
  ```csharp
  public interface IMessageHandler
  {
      string MessageType { get; }
  }

  public interface IMessageHandler<T> : IMessageHandler
  {
      Task HandleAsync(Envelope.MessageEnvelope envelope, T message, CancellationToken cancellationToken);
  }
  ```
- `Consuming/IProcessedMessageStore.cs`:
  ```csharp
  public interface IProcessedMessageStore
  {
      Task<bool> IsProcessedAsync(Guid messageId, CancellationToken cancellationToken);
  }
  ```
  (The consumer only checks; the handler performs the atomic dedup+work insert — see step 14. This keeps the shared library free of EF/Postgres.)
- `Consuming/MessageDeliveryPolicy.cs` — pure, unit-testable logic:
  ```csharp
  public static class MessageDeliveryPolicy
  {
      // Sums the `count` values of every `x-death` entry; 0 when header absent.
      public static int GetRedeliveryCount(IDictionary<string, object?>? headers);
      // A message may be retried while redeliveryCount (0-based) < maxRetryCount.
      public static bool ShouldRetry(int redeliveryCount, int maxRetryCount);
  }
  ```
- `Consuming/MessageQueueConsumer.cs` — `sealed class MessageQueueConsumer : BackgroundService` (`ILogger<T>`, `MessageQueueConnection`, `IOptions<MessageQueueConfigurations>`, `IEnumerable<IMessageHandler>`, `IProcessedMessageStore`):
  - `ExecuteAsync` reconnect loop: while not cancelled → try `ConnectAndConsumeAsync`; on non-cancellation exceptions log warning and `await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken)` then reconnect.
  - `ConnectAndConsumeAsync`: open channel, `await topology.DeclareAsync(channel)`, `channel.BasicQosAsync(0, config.PrefetchCount, false)`, create `AsyncEventingBasicConsumer`, `consumer.ReceivedAsync += ...`, `await channel.BasicConsumeAsync(queue, autoAck: false, consumer)`; await a `TaskCompletionSource` cancelled by `stoppingToken` / channel shutdown.
  - `ReceivedAsync` handler per delivery:
    1. `var envelope = MessageSerializer.Deserialize(args.Body);` on deserialization failure → `await channel.BasicNackAsync(args.DeliveryTag, false, requeue: false)` (poison message → DLQ) and log error.
    2. Find handler for `envelope.MessageType` in the resolved `IEnumerable<IMessageHandler>`; if none → nack with `requeue:false` and log warning.
    3. Idempotency check: `if (await store.IsProcessedAsync(envelope.MessageId))` → log `"Duplicate message {MessageId} ignored"` → ack, return.
    4. `try { await handler.HandleAsync(envelope, envelope.GetPayload<T>(), stoppingToken); await channel.BasicAckAsync(args.DeliveryTag, false); }`
    5. `catch (Exception ex)` → compute `deliveryCount = MessageDeliveryPolicy.GetRedeliveryCount(args.BasicProperties.Headers)`; if `MessageDeliveryPolicy.ShouldRetry(deliveryCount, config.MaxRetryCount)` → log warning with deliveryCount, `await Task.Delay(backoff * (deliveryCount + 1), stoppingToken)`, `await channel.BasicNackAsync(args.DeliveryTag, false, requeue: true)`; else → log error "moved to dead-letter queue", `await channel.BasicNackAsync(args.DeliveryTag, false, requeue: false)` (RabbitMQ routes to DLX → DLQ automatically).
  - Log message lifecycle: received, handled successfully, retry with count, DLQ routing, duplicate ignored, connection lost/recovered.

### 10. Health Check (RabbitMQ)
- `Health/MessageQueueHealthCheck.cs` — `IHealthCheck`: try `await connection.GetConnectionAsync` then open a test channel and close it; return `Healthy` with a short description, or `Unhealthy("Cannot connect to RabbitMQ at {host}:{port}", exception)`. Never throw.

### 11. Messaging DI Extension
- `DependencyInjection/MessageQueueServiceCollectionExtensions.cs`:
  ```csharp
  public static IServiceCollection AddMessageQueue(this IServiceCollection services, IConfiguration configuration)
  {
      services.Configure<MessageQueueConfigurations>(configuration.GetSection("MessageQueue"));
      services.AddSingleton<MessageQueueConnection>();
      services.AddSingleton<IMessageBusPublisher, RabbitMqMessagePublisher>();
      services.AddSingleton<MessageQueueHealthCheck>();
      services.AddHealthChecks().AddCheck<MessageQueueHealthCheck>("message_queue");
      return services;
  }
  ```

### 12. Scaffold `rip.ge.MessageWorker`
- `dotnet new worker -n rip.ge.MessageWorker -o rip.ge.MessageWorker -f net9.0`
- `dotnet sln rip.ge.sln add rip.ge.MessageWorker/rip.ge.MessageWorker.csproj`
- Add references/packages:
  - `dotnet add rip.ge.MessageWorker/rip.ge.MessageWorker.csproj reference rip.ge.Messaging/rip.ge.Messaging.csproj`
  - `Npgsql` 9.0.3, `Npgsql.EntityFrameworkCore.PostgreSQL` 9.0.4, `EFCore.NamingConventions` 9.0.0, `Evolve` 3.2.0, `Microsoft.EntityFrameworkCore.Design` 9.0.5 (PrivateAssets all), `Microsoft.Extensions.Diagnostics.HealthChecks` 9.0.5
  - In the csproj add `<FrameworkReference Include="Microsoft.AspNetCore.App"/>` (for `WebApplication` + `MapHealthChecks`) and, under an ItemGroup, `Migrations\**\*` with `CopyToOutputDirectory=PreserveNewest` (mirrors `rip.ge.Infrastructure`).
- Delete the template `Worker.cs`.

### 13. Worker Data Layer (Idempotency + Projection)
- `Data/Entities/ProcessedMessage.cs` — `Guid Id`, `Guid MessageId` (unique), `string MessageType`, `DateTimeOffset ProcessedAt`.
- `Data/Entities/RegisteredUser.cs` — `Guid Id`, `Guid UserId` (unique), `string UserName`, `string Email`, `string Name`, `DateTimeOffset RegisteredAt`.
- `Data/ProcessedMessageDbContext.cs` — inherits `DbContext`, exposes `DbSet<ProcessedMessage>`, `DbSet<RegisteredUser>`; in `OnModelCreating` use `UseSnakeCaseNamingConvention()` via `.ToSnakeCase()`? No — configure with `builder.HasPostgresExtension(...)` not needed; configure unique indexes: `builder.Entity<ProcessedMessage>().HasIndex(p => p.MessageId).IsUnique();` and `builder.Entity<RegisteredUser>().HasIndex(p => p.UserId).IsUnique();` (naming convention handled by `UseSnakeCaseNamingConvention`).
- `Migrations/V1___Create_Worker_Schema.sql` (Evolve, snake_case, following the existing migration style):
  ```sql
  CREATE TABLE processed_messages (
      id uuid NOT NULL PRIMARY KEY,
      message_id uuid NOT NULL,
      message_type text NOT NULL,
      processed_at timestamptz NOT NULL,
      CONSTRAINT uq_processed_messages_message_id UNIQUE (message_id)
  );

  CREATE TABLE registered_users (
      id uuid NOT NULL PRIMARY KEY,
      user_id uuid NOT NULL,
      user_name text NOT NULL,
      email text NOT NULL,
      name text NOT NULL,
      registered_at timestamptz NOT NULL,
      CONSTRAINT uq_registered_users_user_id UNIQUE (user_id)
  );

  CREATE INDEX ix_processed_messages_message_id ON processed_messages (message_id);
  CREATE INDEX ix_registered_users_user_id ON registered_users (user_id);
  ```
- `Data/ProcessedMessageStore.cs` — `sealed class ProcessedMessageStore(ProcessedMessageDbContext db) : IProcessedMessageStore` with `IsProcessedAsync(messageId, ct)` → `db.ProcessedMessages.AnyAsync(p => p.MessageId == messageId, ct)`.

### 14. Worker Message Handler (atomic dedup + work)
- `Handlers/UserRegisteredMessageHandler.cs` — `sealed class UserRegisteredMessageHandler(ProcessedMessageDbContext db, ILogger<...> logger) : IMessageHandler<UserRegistered>`:
  - `public string MessageType => MessageTypes.UserRegistered;`
  - `HandleAsync(envelope, message, ct)`:
    1. `await using var transaction = await db.Database.BeginTransactionAsync(ct);`
    2. `if (await db.ProcessedMessages.AnyAsync(pm => pm.MessageId == envelope.MessageId, ct))` → log "duplicate ignored", `await transaction.RollbackAsync(ct)`, return.
    3. `db.RegisteredUsers.Add(new RegisteredUser { Id = Guid.NewGuid(), UserId = message.UserId, UserName = message.UserName, Email = message.Email, Name = message.Name, RegisteredAt = message.OccurredOn });`
    4. `db.ProcessedMessages.Add(new ProcessedMessage { Id = Guid.NewGuid(), MessageId = envelope.MessageId, MessageType = envelope.MessageType, ProcessedAt = DateTimeOffset.UtcNow });`
    5. `try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateException) when (violates unique uq_processed_messages_message_id or uq_registered_users_user_id) { await transaction.RollbackAsync(ct); logger.LogInformation("Duplicate ..."); }`
  - This makes repeated delivery (after a crash between work and ack) a safe no-op → effectively-once processing.

### 15. Worker Program + Registration + Configs
- `ServiceRegistration/ConfigurationsExtensions.cs` — `AddConfigurations(this WebApplicationBuilder)` binds `MessageQueue` (via `services.Configure<MessageQueueConfigurations>(configuration.GetSection("MessageQueue"))`).
- `ServiceRegistration/ServicesExtensions.cs` — `AddWorkerServices(this IServiceCollection services)`: `services.AddScoped<ProcessedMessageDbContext>()`? No — DbContext registered in Program (mirrors Api). Registers `services.AddScoped<IProcessedMessageStore, ProcessedMessageStore>(); services.AddScoped<IMessageHandler, UserRegisteredMessageHandler>(); services.AddScoped<ProcessedMessageDbContextHealthCheck>(); services.AddHealthChecks().AddCheck<ProcessedMessageDbContextHealthCheck>("worker_db");`.
- `Health/ProcessedMessageDbContextHealthCheck.cs` — `IHealthCheck` using `db.Database.CanConnectAsync(ct)`.
- `Program.cs` — mirror `rip.ge.Api/Program.cs`:
  ```csharp
  var builder = WebApplication.CreateBuilder(args);
  builder.AddConfigurations();
  builder.Services.AddMessageQueue(builder.Configuration);
  builder.Services.AddDbContext<ProcessedMessageDbContext>(options =>
      options.UseNpgsql(builder.Configuration.GetConnectionString("WorkerDb"), o => o.UseRelationalNulls())
             .UseSnakeCaseNamingConvention());
  builder.Services.AddWorkerServices();
  builder.Services.AddHostedService<MessageQueueConsumer>();

  var app = builder.Build();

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
  ```
- `appsettings.json` — logging defaults; `appsettings.Development.json`:
  ```json
  {
    "Logging": { "LogLevel": { "Default": "Information", "Microsoft.Hosting.Lifetime": "Information" } },
    "ConnectionStrings": { "WorkerDb": "Host=localhost;Port=5432;Database=rip.ge.worker;Username=postgres;Password=postgres" },
    "MessageQueue": {
      "Host": "localhost", "Port": 5672, "VirtualHost": "/",
      "UserName": "guest", "Password": "guest",
      "ExchangeName": "rip.ge.events", "DeadLetterExchangeName": "rip.ge.dlx",
      "QueueName": "rip.ge.user.registered", "DeadLetterQueueName": "rip.ge.user.registered.dlq",
      "RoutingKey": "user.registered",
      "MaxRetryCount": 3, "RetryBackoffMilliseconds": 1000,
      "PrefetchCount": 10, "ConnectionTimeoutSeconds": 10, "RequestedHeartbeatSeconds": 30
    }
  }
  ```
- `Properties/launchSettings.json` — profile `rip.ge.MessageWorker`, `applicationUrl: "http://localhost:9152"`, `DOTNET_ENVIRONMENT=Development`.
- `Dockerfile` — mirror the Api's Dockerfile but publish the worker:
  ```dockerfile
  FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
  WORKDIR /src
  COPY ./rip.ge.Messaging/*.csproj ./rip.ge.Messaging/
  COPY ./rip.ge.MessageWorker/*.csproj ./rip.ge.MessageWorker/
  RUN dotnet restore ./rip.ge.MessageWorker/
  COPY . .
  RUN dotnet publish ./rip.ge.MessageWorker/ -c Release -o /app/publish --no-restore
  FROM mcr.microsoft.com/dotnet/aspnet:9.0
  WORKDIR /app
  COPY --from=build /app/publish .
  EXPOSE 80
  ENTRYPOINT ["dotnet", "rip.ge.MessageWorker.dll"]
  ```

### 16. Producer Integration in `rip.ge.Api`
- `rip.ge.Domain/Security/Services/AuthenticationService.cs` — change `SignUp` from `Task<Result>` to `Task<Result<Guid>>`:
  ```csharp
  public async Task<Result<Guid>> SignUp(SignUpRequest request)
  {
      var result = await userRepository.CreateUser(request.UserName, request.Email, request.Name, request.Password);
      if (!result.IsSuccess)
          return result.Error!;
      var emailResult = await emailVerificationService.SendVerificationEmail(result.Value);
      if (!emailResult.IsSuccess)
          return emailResult.Error!;
      return result.Value;
  }
  ```
- `rip.ge.Api/Security/Controllers/AuthenticationController.cs` — inject `IMessageBusPublisher` and `ILogger<AuthenticationController>`; in `SignUp`:
  ```csharp
  var result = await authenticationService.SignUp(request.MapToDomain());
  if (result.IsSuccess)
      await PublishUserRegisteredAsync(request, result.Value);
  return result.Match(success => Created(), error => StatusCode((int)error.StatusCode, error));

  private async Task PublishUserRegisteredAsync(SignUpRequest request, Guid userId)
  {
      try
      {
          await _messageBusPublisher.PublishAsync(new UserRegistered(userId, request.UserName, request.Email, request.Name, DateTimeOffset.UtcNow));
      }
      catch (Exception ex)
      {
          _logger.LogError(ex, "Failed to publish {MessageType} for user {UserId}", MessageTypes.UserRegistered, userId);
      }
  }
  ```
  Note: the existing test `SignUp_ReturnsConflict_WhenDuplicateUsername` still returns BadRequest and `SignUp_ReturnsSuccess` still returns Created — behavior preserved.
- `rip.ge.Api/ServiceRegistration/ConfigurationsExtensions.cs` — add `builder.AddMessageQueueConfigurations()` binding the `MessageQueue` section.
- `rip.ge.Api/ServiceRegistration/ServicesExtensions.cs` — change signature to `AddServices(this IServiceCollection services, IConfiguration configuration)` and call `services.AddMessageQueue(configuration);`.
- `rip.ge.Api/Program.cs` — update the call to `builder.Services.AddServices(builder.Configuration);`.
- `rip.ge.Api/rip.ge.Api.csproj` — add `<ProjectReference Include="..\rip.ge.Messaging\rip.ge.Messaging.csproj"/>`.
- `rip.ge.Api/appsettings.Development.json` — add the `MessageQueue` section (same defaults as the worker; producer only needs Host/Port/VirtualHost/UserName/Password/ExchangeName/RoutingKey but the section is shared).

### 17. Local Infrastructure
- `docker-compose.yml` (repo root — already referenced by `rip.ge.sln` under Solution Items; create the missing file):
  ```yaml
  services:
    postgres:
      image: postgres:16-alpine
      container_name: ripge-postgres
      environment:
        POSTGRES_USER: postgres
        POSTGRES_PASSWORD: postgres
        POSTGRES_DB: rip.ge
      ports: ["5432:5432"]
      volumes:
        - postgres-data:/var/lib/postgresql/data
        - ./docker/postgres-init:/docker-entrypoint-initdb.d:ro
      healthcheck:
        test: ["CMD-SHELL", "pg_isready -U postgres"]
        interval: 5s
        timeout: 5s
        retries: 5
    rabbitmq:
      image: rabbitmq:3-management-alpine
      container_name: ripge-rabbitmq
      ports: ["5672:5672", "15672:15672"]
      healthcheck:
        test: ["CMD", "rabbitmq-diagnostics", "-q", "ping"]
        interval: 5s
        timeout: 5s
        retries: 5
  volumes:
    postgres-data:
  ```
- `docker/postgres-init/001-create-worker-db.sql`:
  ```sql
  CREATE DATABASE "rip.ge.worker";
  ```

### 18. Api Tests: Publisher Stub + Sign-up Publish Test
- `rip.ge.Api.Tests/Stubs/MessageBusPublisherStub.cs` (mirrors `VerificationTokenSenderStub`):
  ```csharp
  public class MessageBusPublisherStub : IMessageBusPublisher
  {
      public List<object> Published { get; } = new();
      public Task PublishAsync<T>(T message, CancellationToken cancellationToken = default)
      {
          Published.Add(message!);
          return Task.CompletedTask;
      }
      public void Clear() => Published.Clear();
  }
  ```
- `rip.ge.Api.Tests/ApiWebApplicationFactory.cs` — remove any existing `IMessageBusPublisher` descriptor and register the singleton stub (same pattern as the `IVerificationTokenSender` replacement).
- `rip.ge.Api.Tests/ControllerTestsBase.cs` — expose the stub (like `VerificationTokenSenderStub`) and clear it in the constructor.
- `rip.ge.Api.Tests/Security/Controller/AuthenticationControllerTests.cs` — add:
  - `SignUp_PublishesUserRegisteredMessage`: call sign-up, assert exactly one message published, cast to `UserRegistered`, assert `Email == "testuser@rip.ge"`, `UserName == "testuser"`, `Name == "Test User"`, `UserId != Guid.Empty`.
  - `SignUp_DoesNotPublish_WhenDuplicateUsername`: sign up twice with same username, assert second call returns BadRequest and only one message was published.

### 19. Scaffold `rip.ge.MessageWorker.Tests`
- `dotnet new xunit -n rip.ge.MessageWorker.Tests -o rip.ge.MessageWorker.Tests -f net9.0`
- `dotnet sln rip.ge.sln add rip.ge.MessageWorker.Tests/rip.ge.MessageWorker.Tests.csproj`
- Add references: `rip.ge.Messaging`, `rip.ge.MessageWorker`.
- Add packages: `Testcontainers.PostgreSql` 4.5.0 and `Testcontainers.RabbitMq` 4.5.0 (matching the version already used by `rip.ge.Api.Tests`), `Microsoft.EntityFrameworkCore` 9.0.5, `Npgsql` 9.0.3.
- Remove the template `UnitTest1.cs`.

### 20. Worker Tests: Unit Tests
- `MessageSerializerTests.cs`:
  - `SerializeDeserialize_RoundTripsEnvelope`: wrap a `UserRegistered`, serialize, deserialize, assert `MessageId`, `MessageType`, `OccurredOn` and `GetPayload<UserRegistered>()` values match exactly.
- `MessageDeliveryPolicyTests.cs`:
  - `GetRedeliveryCount_NoHeaders_ReturnsZero`
  - `GetRedeliveryCount_WithXDeath_ReturnsSumOfCounts` (build the `x-death` header shape: `IDictionary<string, object?>` with a `List<object?>` of tables containing `("count", long)`)
  - `ShouldRetry_TrueWhenBelowMax`
  - `ShouldRetry_FalseWhenAtOrAboveMax`

### 21. Worker Tests: Round Trip (Testcontainers)
- `RoundTrip/MessageQueueTestContainers.cs` — an `IClassFixture`/collection fixture starting a `RabbitMqContainer` (default guest/guest, port 5672) and a `PostgreSqlContainer` (`WithDatabase("worker_testdb")`, user/pass postgres) once per class, exposing connection strings and an async dispose.
- `RoundTrip/UserRegisteredRoundTripTests.cs` (fixture: RabbitMQ + Postgres containers):
  - Build a test host: register `MessageQueueConfigurations` (pointing at the RabbitMQ container, `MaxRetryCount = 3`, `RetryBackoffMilliseconds = 50`), the `ProcessedMessageDbContext` against the Postgres container, `AddMessageQueue`, `ProcessedMessageStore`, `UserRegisteredMessageHandler`, `AddHostedService<MessageQueueConsumer>`, and run `evolve.Migrate()` + `EnsureCreatedAsync` exactly as the worker Program does.
  - `Publish_Consumes_And_PersistsProjection`: publish a `UserRegistered` via `RabbitMqMessagePublisher`; poll the DbContext until a `RegisteredUser` row with the matching `UserId` appears (timeout ~10s); assert `ProcessedMessage` row exists with the same `MessageId`.
  - `DuplicatePublish_IsProcessedOnce`: publish the same `MessageId` twice (reuse the envelope — re-serialize with a fixed `MessageId` by publishing via the publisher twice using two messages with the same `MessageId` is not possible via `PublishAsync`; instead test at the handler level OR publish once, then invoke `UserRegisteredMessageHandler` again with the same envelope+message, assert only one `RegisteredUser` row and one `ProcessedMessage` row).
  - `HandlerThrows_MovesToDeadLetterQueue`: register a throwing `IMessageHandler` (stub returning the same `MessageType` as `UserRegistered`, always throwing), publish a message, poll until a message is available on queue `rip.ge.user.registered.dlq` (consume from the DLQ and assert a message is received) and assert the source queue is empty; assert it was retried exactly `MaxRetryCount` times first (observable via DLQ arrival and/or handler invocation counter).
  - All round-trip tests use real RabbitMQ + Postgres via Testcontainers; no fake channels.

### 22. Documentation
- `docs/messaging/README.md` — document (the task explicitly requires documentation):
  - Architecture diagram (text/mermaid): Api → `rip.ge.events` → `rip.ge.user.registered` → Worker → Postgres (`rip.ge.worker`) / DLX → DLQ.
  - Message contract: `UserRegistered` fields + JSON example + `MessageEnvelope` schema (messageId/messageType/occurredOn/payload).
  - Producer responsibilities (Api), consumer responsibilities (Worker).
  - Queue/topic names table (exchange, queue, routing keys, DLX, DLQ).
  - Retry behavior (max retry count, backoff formula, x-death counting).
  - Dead-letter handling (DLX declaration, routing, monitoring).
  - Idempotency (ProcessedMessage dedup + unique indexes + atomic transaction).
  - Configuration reference (all `MessageQueue` + `ConnectionStrings:WorkerDb` keys and defaults).
  - Logging (structured events emitted).
  - Health checks (`/health` endpoints, checks, statuses).
  - How to run locally (`docker compose up -d`, run Api, run Worker, RabbitMQ management UI at http://localhost:15672 guest/guest).
  - How to run tests (`dotnet test rip.ge.sln`).

### 23. Validation
- Run every command in the `Validation Commands` section and fix all failures before declaring the task complete.

## Testing Strategy
### Unit Tests
- `rip.ge.Messaging` internals via `rip.ge.MessageWorker.Tests`:
  - `MessageSerializerTests` — envelope serialization/deserialization round-trip, payload decode, message-type stability.
  - `MessageDeliveryPolicyTests` — `x-death` redelivery counting and retry decision boundaries (pure logic, no broker).
- `rip.ge.Api.Tests`:
  - `SignUp_PublishesUserRegisteredMessage` — producer fires the contract with correct fields.
  - `SignUp_DoesNotPublish_WhenDuplicateUsername` — publish only happens on success.
  - Existing tests (`SignUp_ReturnsSuccess`, `SignIn_ReturnsSuccess`, etc.) must remain green — they prove behavior preservation with the publisher stubbed.

### Integration Tests
- `UserRegisteredRoundTripTests` (Testcontainers RabbitMQ + PostgreSQL):
  - Full producer → queue → consumer → projection + dedup persistence.
  - Idempotency: repeated delivery of the same message produces exactly one projection row.
  - DLQ: permanently failing handler is retried `MaxRetryCount` times then lands on `rip.ge.user.registered.dlq`.

### Edge Cases
- Broker down at publish time → sign-up still succeeds (publish wrapped in try/catch).
- Broker down at worker startup → consumer reconnect loop retries every 5s.
- Poison message (undeserializable body) → nacked `requeue:false` → DLQ, never blocks the queue.
- Unknown `MessageType` → nacked `requeue:false` → DLQ, logged.
- Duplicate delivery after crash between work-commit and ack → handler transaction detects unique violation, no-op, ack.
- Retry exhaustion → DLQ routing via `x-dead-letter-exchange` (RabbitMQ-side), not manual republish.
- Graceful shutdown → consumer stops consuming and exits cleanly on `stoppingToken`.

## Acceptance Criteria
1. `rip.ge.sln` contains new projects `rip.ge.Messaging`, `rip.ge.MessageWorker`, and `rip.ge.MessageWorker.Tests`, all in this repository (no new repo/solution/worktree).
2. `dotnet build rip.ge.sln` succeeds with zero warnings/errors.
3. `dotnet test rip.ge.sln` passes: all pre-existing `rip.ge.Api.Tests` remain green AND the new Api publish tests + worker tests pass (requires Docker for Testcontainers and the .NET 9 runtime installed).
4. A successful `POST /api/authentication/signup` publishes a `UserRegistered` message carrying the created user's id; a failed sign-up publishes nothing.
5. Broker failure during sign-up does not change the sign-up response (behavior preserved).
6. The worker consumes `UserRegistered`, persists a `registered_users` projection row and a `processed_messages` dedup row in database `rip.ge.worker`.
7. A duplicated message id is processed exactly once (idempotency).
8. A failing handler is retried up to `MaxRetryCount` (default 3) times and then routed to dead-letter queue `rip.ge.user.registered.dlq` via DLX `rip.ge.dlx`.
9. `MessageQueueConfigurations` binds from appsettings `MessageQueue` section in both Api and Worker; worker connects via `ConnectionStrings:WorkerDb`.
10. The worker exposes `/health` mapping a RabbitMQ health check and a worker-DB health check.
11. Producer/consumer use structured `ILogger<T>` logging for publish, consume, retry, DLQ, duplicate, and connection events.
12. `docker-compose.yml` (root) provides postgres + rabbitmq and creates the worker database via init SQL.
13. `docs/messaging/README.md` documents contracts, topology, producer/consumer responsibilities, retry, DLQ, idempotency, configuration, logging, health checks, and test instructions.
14. No changes to the `Test/` reference directory and no behavior changes to existing endpoints/tests.

## Validation Commands
Execute every command to validate the work is complete with zero regressions.

Prerequisites (documented in `.app_config.yaml`): Docker daemon running (Testcontainers), .NET 9 runtime installed (see step 1).

- `dotnet build rip.ge.sln` — build check (`.app_config.yaml` `commands.build`)
- `dotnet build --no-restore rip.ge.sln` — syntax check (`.app_config.yaml` `commands.syntax_check`)
- `dotnet test rip.ge.Api.Tests/rip.ge.Api.Tests.csproj` — existing + new Api tests (`.app_config.yaml` `commands.test`; runs against Testcontainers.PostgreSql)
- `dotnet test rip.ge.MessageWorker.Tests/rip.ge.MessageWorker.Tests.csproj` — new worker unit + round-trip tests (Testcontainers RabbitMQ + PostgreSQL)
- `dotnet test rip.ge.sln` — full-suite regression gate (all projects)

> No browser/HTTP probes against a running app here: this feature is backend-only and its runtime behavior is covered by the integration tests above.

## Notes
- **Runtime gap:** only .NET 8 and .NET 10 runtimes are installed; `dotnet build` works via SDK 10 targeting packs, but `dotnet test` aborts without the net9.0 runtime. Install it (step 1) before running tests.
- **Testcontainers:** keep `Testcontainers.RabbitMq` at the same 4.5.0 major as the existing `Testcontainers.PostgreSql` in `rip.ge.Api.Tests` to stay consistent; separate test projects may still pin their own versions.
- **RabbitMQ.Client 7.x** uses async APIs (`CreateConnectionAsync`, `CreateChannelAsync`, `BasicPublishAsync`, `BasicConsumeAsync`, `BasicAckAsync`, `BasicNackAsync`); channels are not thread-safe — one channel per publish/consume operation. Automatic connection recovery is on by default.
- **DLQ strategy** uses RabbitMQ's native `x-dead-letter-exchange`/`x-dead-letter-routing-key` queue arguments so RabbitMQ itself moves nacked (`requeue:false`) messages to the DLQ — no manual republishing.
- **Idempotency** is enforced at the worker by inserting `processed_messages` (unique `message_id`) together with the projection row in one transaction; unique-index violations on redelivery are treated as successful no-ops.
- **Producer failure isolation:** the Api wraps `PublishAsync` in try/catch + structured logging so RabbitMQ downtime never breaks sign-up. The `ApiWebApplicationFactory` replaces the publisher with `MessageBusPublisherStub`, so existing tests never need a broker.
- `rip.ge.Domain/Security/Services/AuthenticationService.SignUp` return type changes `Result` → `Result<Guid>`; the controller's `Match` usage is unchanged so HTTP behavior and the existing Api tests are preserved.
- The Api project SDK is `Microsoft.NET.Sdk.Worker` hosting a `WebApplication`; the worker intentionally uses the same shape (`Microsoft.NET.Sdk.Worker` + `FrameworkReference Microsoft.AspNetCore.App`) to stay consistent.
- `docker-compose.yml` is already listed as a Solution Item in `rip.ge.sln` but the file is missing — create it at the repo root.
- Do not modify anything under `Test/` (reference copy) or the `docs/tasks/` directory other than the plan file.
