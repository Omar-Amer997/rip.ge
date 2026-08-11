# rip.ge Messaging

Asynchronous message queue integration between the **rip.ge Api** and the new
independent **rip.ge.Messaging.Worker** service, backed by **RabbitMQ**.

## Architecture

```
┌──────────────┐   publish UserRegisteredMessage   ┌──────────────────────┐
│  rip.ge.Api  │ ─────────────────────────────────► │      RabbitMQ        │
│  (producer)  │    exchange: rip.ge.messages      │  (3-management)      │
└──────────────┘         key: user.registered       └───────────┬──────────┘
                                                                │ consume
                                                        ┌───────▼──────────┐
                                                        │ rip.ge.Messaging │
                                                        │ .Worker (consumer│
                                                        │  + "welcome mail")│
                                                        └──────────────────┘
```

The API's existing behavior is preserved: publishing is **best-effort** — if the
broker is unavailable the publish is logged as an error and the signup still
completes as before. A production deployment should wrap publishing in an
**outbox pattern** (transactional DB write + background relay) so no message is
ever lost; that is out of scope for this task and documented here for operators.

## Projects

| Project | Role |
|---|---|
| `rip.ge.Messaging.Contracts` | Shared message contract, topology constants, configuration POCO |
| `rip.ge.Api` | Producer: publishes `UserRegisteredMessage` after signup |
| `rip.ge.Messaging.Worker` | Independent Worker service: consumes and reacts (log-only welcome email) |
| `rip.ge.Messaging.Worker.Tests` | xUnit + Testcontainers.RabbitMq tests |

## Message contract

`UserRegisteredMessage` (namespace `rip.ge.Messaging.Contracts.Messages`):

| Field | Type | Notes |
|---|---|---|
| `MessageId` | `Guid` | Idempotency key; unique per publish |
| `UserId` | `Guid` | Created user id |
| `Email` | `string` | User email |
| `UserName` | `string` | User name |
| `Name` | `string` | Display name |
| `OccurredAtUtc` | `DateTime` | Signup timestamp (UTC) |

Serialized as JSON (`application/json`, persistent delivery, AMQP `MessageId`
property set).

## Topology (authoritative)

Single source of truth: `MessagingTopology` in `rip.ge.Messaging.Contracts`.

| Kind | Name | Purpose |
|---|---|---|
| Exchange | `rip.ge.messages` | Direct exchange; producer publishes here |
| Queue | `rip.ge.messages` | Main queue consumed by the worker; `x-dead-letter-exchange = rip.ge.messages.retry`, `x-dead-letter-routing-key = user.registered` |
| Exchange | `rip.ge.messages.retry` | Direct exchange for retry routing |
| Queue | `rip.ge.messages.retry` | Parking queue; `x-message-ttl = RetryQueueTtlSeconds` (30 s), `x-dead-letter-exchange = rip.ge.messages`, `x-dead-letter-routing-key = user.registered`; bound to the retry exchange with `user.registered` |
| Exchange | `rip.ge.messages.dlx` | Dead-letter exchange for permanently failed messages |
| Queue | `rip.ge.messages.dlq` | Parked permanently-failed messages (manual ops / audit); bound to the DLX with `user.registered.dlq` |

All exchanges/queues are **durable** and declared idempotently by
`MessagingTopologyInitializer` on worker start (RabbitMQ.Client topology
recovery re-declares them after a reconnect).

## Producer responsibilities

- `IUserRegisteredMessagePublisher` (Domain) → `RabbitMqUserRegisteredMessagePublisher` (Infrastructure).
- After a successful signup, `AuthenticationService.SignUp` publishes a
  `UserRegisteredMessage` (`MessageId = Guid.NewGuid()`).
- Publishes to `rip.ge.messages` with routing key `user.registered`, persistent
  JSON, AMQP `MessageId` set.
- Failures are **logged and swallowed** so the HTTP signup result is unchanged
  (see the outbox caveat above).

## Consumer responsibilities

- `UserRegisteredMessageConsumer` (`BackgroundService`, prefetch = 1, `autoAck = false`).
- Pipeline per message:
  1. **Deserialize** — malformed/poison payloads are routed straight to the DLQ (no retry).
  2. **Idempotency** — `IIdempotencyStore.TryMarkAsync`; duplicates of an already
     completed message are acked and skipped.
  3. **Handle** — `IUserRegisteredMessageHandler` (currently the log-only
     `WelcomeEmailHandler`, mirroring the Api's `PlaceholderMailClient` pattern).
     On success the message is marked completed and acked.
  4. **Failure** — `RetryPolicy.ShouldRetry` reads the RabbitMQ `x-death` header:
     retry count for `rip.ge.messages` `< MaxRetries` → `BasicReject(requeue: false)`
     (DLX routes to the retry queue; after TTL it dead-letters back to the main queue).
     Otherwise the message is republished to the DLX (`user.registered.dlq`) and the
     original is acked.

## Retry behavior

- Transient handler failures reject the delivery (no requeue) → it flows
  main → retry queue → (TTL) → main, repeating up to `MaxRetries` (3).
- The retry count is derived from the `x-death` header entries whose `queue`
  matches the main queue name.
- After `MaxRetries`, the message is parked on `rip.ge.messages.dlq` and the
  original delivery is acked (no redelivery storm).

## Dead-letter handling

- **Poison messages** (unparseable) → straight to DLQ.
- **Exhausted retries** (transient failures after `MaxRetries`) → DLQ.
- The DLQ is an operations queue: inspect with the RabbitMQ management UI
  (`http://localhost:15672`, guest/guest), and republish manually after fixing
  the root cause, or drop it if it is noise.

## Idempotency

- Every message carries a `MessageId`.
- `InMemoryIdempotencyStore` deduplicates within a single process for a TTL
  window (1 hour): `TryMarkAsync` claims a message (retries of an unfinished
  message are allowed), `CompleteAsync` marks it done, and later duplicates are
  acked and skipped.
- **Durability caveat**: the in-memory store is per-instance. For multi-instance
  deployments replace `IIdempotencyStore` with a shared store (Redis/DB) — the
  interface is the extension point.

## Configuration

Both apps read a `Messaging` section (see `MessagingConfigurations`):

| Key | Default | Notes |
|---|---|---|
| `Host` | `localhost` | Broker host |
| `Port` | `5672` | AMQP port |
| `Username` / `Password` | `guest` / `guest` | Credentials (env-supplied in prod) |
| `VirtualHost` | `/` | Virtual host |
| `Exchange` | `rip.ge.messages` | Publish exchange |
| `RoutingKey` | `user.registered` | Publish routing key |
| `RetryQueueTtlSeconds` | `30` | Retry parking TTL |
| `MaxRetries` | `3` | Max transient-failure retries |

Production values are supplied via environment (e.g.
`Messaging__Host`, `Messaging__Port`); no secrets are hardcoded.

## Health checks

- Api: `GET /health` — `rabbitmq` check pings the broker via
  `RabbitMqChannelProvider` and reports `Healthy`/`Unhealthy`.
- Worker: `GET /health` (default `http://localhost:5270/health`) — reports
  broker connectivity **and** consumer state (`Healthy` only when connected
  and consuming).

## Logging

Serilog console output on both apps. Key decisions are logged with the message
id: publish success/failure, consume, duplicate-skip, retry-reject, DLQ routing,
and exhausted-retries.

## Running locally

```bash
docker compose up -d rabbitmq     # RabbitMQ 3-management on 5672 / 15672
dotnet run --project rip.ge.Api
dotnet run --project rip.ge.Messaging.Worker
```

RabbitMQ management UI: `http://localhost:15672` (guest/guest).
Worker health: `http://localhost:5270/health`.

## Tests

```bash
dotnet test rip.ge.Api.Tests/rip.ge.Api.Tests.csproj
dotnet test rip.ge.Messaging.Worker.Tests/rip.ge.Messaging.Worker.Tests.csproj
```

Integration tests use `Testcontainers.RabbitMq` (a Docker daemon is required)
and cover: producer delivery, signup-publish, consume-exactly-once, duplicate
skip, poison → DLQ, and transient-failure retry → DLQ. Unit tests cover the
idempotency store and the retry policy.
