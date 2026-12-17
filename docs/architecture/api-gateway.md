# API Gateway (Considered, Not Adopted for MVP)

## Decision

No API gateway for MVP. The backend is a single deployable ASP.NET Core API — Vertical Slice/CQRS, one project, one deployment (see [backend-architecture.md](backend-architecture.md)) — fronting SQL Server, Redis, Service Bus, and SignalR. A gateway earns its keep when there's a fleet of backend services to route between and centralize cross-cutting concerns for; there isn't one here. The concerns a gateway would centralize are already handled directly in the API: Entra External ID bearer-token validation (see [../auth/authentication-strategy.md](../auth/authentication-strategy.md)), CORS and rate limiting via ASP.NET Core middleware (see the MVP doc's Security Checklist). Adding a gateway now would mean an extra network hop and another component to deploy, monitor, and keep in sync with the API's routes, for no functional gain at this scale.

## Options considered

| Option | Verdict | Why |
|---|---|---|
| No gateway | ✅ Chosen | Single backend service — Next.js calls the API directly via the existing Axios interceptor pattern |
| **YARP** (Microsoft) | Preferred, if revisited | A reverse-proxy *library*, not a standalone product — drops into an ASP.NET Core project rather than requiring a new service to operate, fits the all-.NET/Aspire-orchestrated stack (see [dotnet-aspire.md](dotnet-aspire.md)), and is actively maintained by Microsoft |
| Ocelot | Considered, not preferred | A more full-featured API gateway *framework* (routing, request aggregation, rate limiting, auth all built in) — more capability than this project needs, and its maintenance cadence has been comparatively slower than YARP's recently |

## When to revisit

- The backend splits into more than one deployable service — e.g. the Functions-based async layer in [messaging.md](messaging.md) grows from queue-triggered jobs into its own callable API
- A second client with different rate-limit/auth/routing needs shows up (native mobile, third-party integrations — see the MVP doc's Post-MVP Features)
- Cross-cutting concerns (auth, rate limiting, request aggregation) start getting duplicated across more than one backend service instead of living in the one API project

If any of those happen, start with **YARP** over Ocelot, for the reasons above.
