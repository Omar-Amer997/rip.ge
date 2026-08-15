# Message Queue Service

The `rip.ge` solution hands work from the API to an independently deployable worker asynchronously via RabbitMQ. This document describes the contracts, topology, retry/dead-letter behavior, idempotency, configuration, logging, health checks, and how to run and test everything locally.

## Architecture

```mermaid
flowchart LR
    subgraph Api[rip.ge.Api]
        P[AuthenticationController]
        PUB[RabbitMqMessagePublisher]
    end
    subgraph Rabbit[RabbitMQ]
        EV[(rip.ge.events)]
        Q[(rip.ge.user.registered)]
        DLX[(rip.ge.dlx)]
        DLQ[(rip.ge.user.registered.dlq)]
    end
    subgraph Worker[rip.ge.MessageWorker]
        CON[MessageQueueConsumer]
        H[UserRegisteredMessageHandler]
    end
    subgraph Postgres[PostgreSQL rip.ge.worker]
        RU[(registered_users)]
        PM[(processed_messages)]
    end

    P -->|"POST /api/authentication/signup"| PUB
    PUB -->|"publish UserRegistered"| EV
    EV -->|"routing key user.registered"| Q
    Q --> CON
    CON --> H
    H --> RU
    H --> PM
    Q -. "x-dead-letter-exchange = rip.ge.dlx" .-> DLX
    DLX -->|"routing key rip.ge.user.registered.dlq"| DLQ
```

Flow: the API publishes a `UserRegistered` message after a successful sign-up. The worker consumes it, writes a `registered_users` projection row plus a `processed_messages` dedup row in one transaction, and acknowledges the message. If the handler keeps failing, the message is retried up to `MaxRetryCount` times and then routed to the dead-letter queue.

Projects:

- `rip.ge.Messaging` — shared class library: contracts, envelope, serialization, topology, connection, publisher, consumer infrastructure, retry policy, health check, DI registration.
- `rip.ge.MessageWorker` — new independent service (`Microsoft.NET.Sdk.Worker` + `FrameworkReference Microsoft.AspNetCore.App`, hosted with `WebApplication` exactly like `rip.ge.Api`). Runs the consumer as a hosted `BackgroundService`, owns its own `rip.ge.worker` database.
- `rip.ge.Api` — producer; publishes `UserRegistered` after successful sign-up without blocking the response on the broker.
- `rip.ge.MessageWorker.Tests` — unit + Testcontainers integration tests.

## Message contract

### `UserRegistered`

```csharp
public record UserRegistered(
    Guid UserId,
    string UserName,
    string Email,
    string Name,
    DateTimeOffset OccurredOn);
```

Published on every successful sign-up with the newly created user's id. `OccurredOn` is the sign-up timestamp (`DateTimeOffset.UtcNow`).

JSON payload example:

```json
{
  "userId": "3f4c8e2a-9d1b-4f6a-8c2e-1a2b3c4d5e6f",
  "userName": "alice",
  "email": "alice@rip.ge",
  "name": "Alice",
  "occurredOn": "2026-08-13T10:00:00+00:00"
}
```

### `MessageEnvelope`

Every payload is wrapped before it crosses the wire:

```csharp
public sealed record MessageEnvelope(
    Guid MessageId,          // unique per message → idempotency key
    string MessageType,      // "rip.ge.UserRegistered"
    DateTimeOffset OccurredOn,
    JsonElement Payload);    // serialized contract
```

```json
{
  "messageId": "0d9b1f4e-7a2c-4f8e-9b3d-5c6a7b8c9d0e",
  "messageType": "rip.ge.UserRegistered",
  "occurredOn": "2026-08-13T10:00:00+00:00",
  "payload": { "userId": "...", "userName": "alice", "email": "alice@rip.ge", "name": "Alice", "occurredOn": "..." }
}
```

Serialization is System.Text.Json with camelCase (`JsonSerializerDefaults.Web`), shared options in `MessageSerializer.Options`.

Message type constants live in `rip.ge.Messaging/MessageTypes.cs`:

| Constant | Value |
| --- | --- |
| `MessageTypes.UserRegistered` | `rip.ge.UserRegistered` |

## Producer and consumer responsibilities

### Producer (`rip.ge.Api`)

- After `AuthenticationService.SignUp` succeeds (now returns `Result<Guid>`), `AuthenticationController.SignUp` calls `PublishUserRegisteredAsync`.
- Publishing is fire-and-forget with `try/catch` + structured error logging. A broker failure never changes the sign-up HTTP response (behavior preserved).
- `RabbitMqMessagePublisher.PublishAsync<T>` wraps the message in an envelope, declares the topology idempotently, and publishes a persistent message with `ContentType: application/json`, `DeliveryMode: Persistent`, `MessageId`, `Type`, and `Timestamp` properties.

### Consumer (`rip.ge.MessageWorker`)

- `MessageQueueConsumer` (hosted `BackgroundService`):
  - Reconnect loop: on connection loss it logs a warning and retries every 5 seconds.
  - Opens a channel, declares topology, sets prefetch (`PrefetchCount`), consumes with `autoAck: false`.
  - Per delivery: deserialize → dispatch to the handler registered for `MessageType` → idempotency check → `HandleAsync` → ack. On failure, applies the retry policy (below).
  - Poison messages (undeserializable body) and unknown message types are nacked with `requeue: false` so they land on the DLQ instead of blocking the queue.
- `UserRegisteredMessageHandler` writes the projection + dedup row atomically (see Idempotency).

## Queue topology

All names are constants in `rip.ge.Messaging/Topology/QueueNames.cs`; declaration is idempotent (`MessageQueueTopology.DeclareAsync`).

| Entity | Name | Type | Notes |
| --- | --- | --- | --- |
| Events exchange | `rip.ge.events` | topic | durable |
| Dead-letter exchange | `rip.ge.dlx` | direct | durable |
| Work queue | `rip.ge.user.registered` | durable | args: `x-dead-letter-exchange = rip.ge.dlx`, `x-dead-letter-routing-key = rip.ge.user.registered.dlq` |
| Dead-letter queue | `rip.ge.user.registered.dlq` | durable | bound to `rip.ge.dlx` with routing key `rip.ge.user.registered.dlq` |
| Binding | `user.registered` (work queue) | — | queue bound to `rip.ge.events` with routing key `user.registered` |

## Retry behavior

A failing handler is retried up to `MaxRetryCount` (default 3) times, then the message is routed to the dead-letter queue.

- The retry counter travels with the message as a custom header `x-retry-count` (an AMQP long-int). On the first failure the count is 0 and the message is retried; each retry re-publishes the message (same `MessageId`, `Type`, body) with the header incremented, then acknowledges the original delivery. This keeps retries explicit and testable.
- Backoff is linear: `RetryBackoffMilliseconds * (deliveryCount + 1)` before each retry (default 50–300 ms in tests, 1–3 s in development defaults).
- `MessageDeliveryPolicy.GetRedeliveryCount(headers)` reads `x-retry-count` first and falls back to summing the `count` values of any `x-death` entries (0 when the header is absent). `ShouldRetry(redeliveryCount, maxRetryCount)` is true while `redeliveryCount < maxRetryCount`.
- RabbitMQ does not add or increment `x-death` on a plain requeue (it only stamps `x-death` when a message is dead-lettered), so the consumer tracks retries with the explicit `x-retry-count` header instead of relying on broker-managed headers.

## Dead-letter handling

- The work queue declares `x-dead-letter-exchange` / `x-dead-letter-routing-key` so RabbitMQ itself moves messages to the DLQ — no manual republishing to the DLQ.
- A message reaches the DLQ when: retries are exhausted, the body is undeserializable, or no handler matches the `MessageType`.
- The dead-lettered message carries the `x-retry-count` header and an `x-death` entry (reason `rejected`), which is useful for monitoring/forensics. Consume from `rip.ge.user.registered.dlq` to inspect or replay failed messages.

## Idempotency

The worker guarantees an exactly-once effect per `MessageId`:

1. The consumer checks `IProcessedMessageStore.IsProcessedAsync(MessageId)` before dispatch and acks a duplicate without re-running work.
2. `UserRegisteredMessageHandler` runs inside a transaction that inserts the `registered_users` projection row and the `processed_messages` dedup row together, then commits.
3. `processed_messages.message_id` and `registered_users.user_id` have unique constraints (`uq_processed_messages_message_id`, `uq_registered_users_user_id`). If a crash between commit and ack causes a redelivery, the handler detects the unique violation, rolls back, and treats it as a no-op.

## Configuration

`MessageQueueConfigurations` binds from the `MessageQueue` section in both the Api and the Worker (`rip.ge.Api/appsettings.Development.json`, `rip.ge.MessageWorker/appsettings.Development.json`).

| Key | Default | Description |
| --- | --- | --- |
| `MessageQueue:Host` | `localhost` | RabbitMQ host |
| `MessageQueue:Port` | `5672` | RabbitMQ AMQP port |
| `MessageQueue:VirtualHost` | `/` | RabbitMQ vhost |
| `MessageQueue:UserName` | `guest` | RabbitMQ user |
| `MessageQueue:Password` | `guest` | RabbitMQ password |
| `MessageQueue:ExchangeName` | `rip.ge.events` | events exchange |
| `MessageQueue:DeadLetterExchangeName` | `rip.ge.dlx` | DLX |
| `MessageQueue:QueueName` | `rip.ge.user.registered` | work queue |
| `MessageQueue:DeadLetterQueueName` | `rip.ge.user.registered.dlq` | DLQ |
| `MessageQueue:RoutingKey` | `user.registered` | binding key |
| `MessageQueue:MaxRetryCount` | `3` | retries before DLQ |
| `MessageQueue:RetryBackoffMilliseconds` | `1000` | linear backoff base |
| `MessageQueue:PrefetchCount` | `10` | consumer prefetch |
| `MessageQueue:ConnectionTimeoutSeconds` | `10` | connection timeout |
| `MessageQueue:RequestedHeartbeatSeconds` | `30` | requested heartbeat |

Worker connection string:

```json
"ConnectionStrings": {
  "WorkerDb": "Host=localhost;Port=5432;Database=rip.ge.worker;Username=postgres;Password=postgres"
}
```

The worker DbContext uses `UseNpgsql(...).UseSnakeCaseNamingConvention()`, and its schema is created with Evolve migrations from `rip.ge.MessageWorker/Migrations/V1___Create_Worker_Schema.sql`.

## Logging

Structured `ILogger<T>` events emitted by the producer and consumer:

- `Publishing {MessageType} message {MessageId}` / `Published ...`
- `Received {MessageType} message {MessageId}`
- `Handled {MessageType} message {MessageId}`
- `Handler failed for {MessageType} message {MessageId} (redelivery {DeliveryCount}); scheduling retry`
- `Handler failed for {MessageType} message {MessageId} after {DeliveryCount} redeliveries; moving to dead-letter queue`
- `Duplicate message {MessageId} ignored`
- `Message queue connection lost; reconnecting in {ReconnectDelaySeconds} seconds`
- `Failed to publish {MessageType} for user {UserId}` (Api, never thrown to the caller)
- `No handler for message type {MessageType}; routing to dead-letter queue`
- `Failed to deserialize message {DeliveryTag}; routing to dead-letter queue`

## Health checks

- Worker exposes `GET /health` via `MapHealthChecks("/health")`:
  - `message_queue` — `MessageQueueHealthCheck`: opens a test channel against RabbitMQ; `Healthy`/`Unhealthy`.
  - `worker_db` — `ProcessedMessageDbContextHealthCheck`: `CanConnectAsync` against the worker database.
- The Api also registers the `message_queue` check through `AddMessageQueue` so its `/health` reports broker availability too.

## Running locally

1. Start infrastructure:

   ```bash
   docker compose up -d
   ```

   This starts Postgres 16 (`rip.ge.postgres`) and RabbitMQ 3 management (`rip.ge-rabbitmq`). The init SQL in `docker/postgres-init/001-create-worker-db.sql` creates the `rip.ge.worker` database. RabbitMQ management UI: http://localhost:15672 (guest/guest).

2. Run the Api:

   ```bash
   dotnet run --project rip.ge.Api
   ```

3. Run the Worker:

   ```bash
   dotnet run --project rip.ge.MessageWorker
   ```

4. Sign up a user (`POST /api/authentication/signup`), then check the worker database for the `registered_users` and `processed_messages` rows.

## Tests

```bash
dotnet test rip.ge.sln
```

- `rip.ge.Api.Tests` — existing sign-up/sign-in behavior plus `SignUp_PublishesUserRegisteredMessage` and `SignUp_DoesNotPublish_WhenDuplicateUsername`. The publisher is replaced by `MessageBusPublisherStub` so Api tests never need a broker.
- `rip.ge.MessageWorker.Tests`:
  - `MessageSerializerTests` — envelope round-trip.
  - `MessageDeliveryPolicyTests` — redelivery counting and retry boundaries.
  - `UserRegisteredRoundTripTests` (Testcontainers RabbitMQ + PostgreSQL) — full producer → queue → consumer → projection + dedup persistence, idempotency on duplicate delivery, and retry-exhaustion → DLQ with an invocation counter asserting exactly `MaxRetryCount + 1` handler calls.

Tests require Docker (for Testcontainers) and the .NET 9 runtime.
