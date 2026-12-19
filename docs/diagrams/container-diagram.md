# C4 Level 2: Container Diagram

Updated from the original MVP doc to reflect CQRS/Wolverine ([../docs/architecture/backend-architecture.md](../architecture/backend-architecture.md)), async messaging ([../docs/architecture/messaging.md](../architecture/messaging.md)), SignalR ([colorlyb-web/docs/colorlyb-web/docs/realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/realtime-signalr.md)), and Seq ([../docs/observability/telemetry-strategy.md](../observability/telemetry-strategy.md)).

```mermaid
graph TB
    subgraph Client["Client (Browser / Installed PWA)"]
        NextJS["NextJS 16<br/>(SPA + SSR)"]
        Canvas["Canvas API<br/>(Color extraction — see colorlyb-web/docs/camera-color-extraction.md)"]
        Barcode["BarcodeDetector / zxing-wasm<br/>(Existences barcode scanning)"]
        Zustand["Zustand Store<br/>(State mgmt)"]
        SignalRClient["SignalR Client<br/>(background-job events)"]
    end

    subgraph Backend["Azure App Service"]
        Minimal["ASP.NET Core<br/>Minimal APIs"]
        EndpointPipeline["Endpoint pipeline<br/>(SQL retry filter → Validation)"]
        Handlers["Command/Query Handlers<br/>(CQRS use cases)"]
    end

    subgraph Async["Async Processing"]
        ServiceBus["Azure Service Bus<br/>(Queues)"]
        Functions["Azure Functions<br/>(Queue-triggered workers)"]
    end

    subgraph RealTime["Real-Time"]
        SignalRService["Azure SignalR Service<br/>(Serverless)"]
    end

    subgraph Data["Data Layer"]
        SQLServer["Azure SQL Server<br/>(Paint DB, Stored Procs)"]
        Cache["Redis Cache<br/>(Color-match cache)"]
    end

    subgraph Observability["Observability"]
        Seq["Seq<br/>(Structured logs)"]
        Monitor["Azure Monitor<br/>(Traces/metrics via OpenTelemetry)"]
    end

    subgraph External["External Services"]
        DocIntel["Azure AI Document Intelligence<br/>(brand-code OCR for Existences)"]
    end

    NextJS -->|HTTPS REST| Minimal
    NextJS -->|WebSocket| SignalRClient
    SignalRClient -->|Connects| SignalRService
    Canvas -->|Used by| NextJS
    Barcode -->|Used by| NextJS
    Zustand -->|Used by| NextJS

    Minimal -->|Runs| EndpointPipeline
    EndpointPipeline -->|Calls| Handlers

    Handlers -->|EXEC Stored Procs / Dapper| SQLServer
    Handlers -->|Cache hit/set| Cache
    Handlers -->|Publishes messages| ServiceBus
    Minimal -->|Hosts hub, negotiate| SignalRService

    ServiceBus -->|Triggers| Functions
    Functions -->|EXEC Stored Procs / Dapper| SQLServer
    Functions -->|Pushes completion events| SignalRService

    Handlers -->|One photo per "Read code"| DocIntel

    EndpointPipeline -.->|Logs| Seq
    EndpointPipeline -.->|Traces/metrics| Monitor
    Functions -.->|Logs| Seq
    Functions -.->|Traces/metrics| Monitor
```
