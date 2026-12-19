# Azure Resource Architecture

Updated from the original MVP doc: Azure AD B2C → Microsoft Entra External ID ([../docs/auth/authentication-strategy.md](../auth/authentication-strategy.md)), adds Service Bus + Azure Functions ([../docs/architecture/messaging.md](../architecture/messaging.md)), Azure SignalR Service ([colorlyb-web/docs/realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/realtime-signalr.md)), and Seq alongside Application Insights ([../docs/observability/telemetry-strategy.md](../observability/telemetry-strategy.md)). Further updated to add self-hosted Meilisearch on Container Apps ([../docs/architecture/search-strategy.md](../architecture/search-strategy.md)), a dedicated Blob Storage account for user avatars ([../docs/architecture/user-avatar-storage.md](../architecture/user-avatar-storage.md)). Azure AI Content Safety (the comment pre-screen) was removed with the community features (pendings #49). Every resource here is provisioned by a Terraform module — see [../docs/infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md) for the module-to-resource mapping.

```mermaid
graph TB
    Client["Web Browser / Installed PWA<br/>(www.&lt;domain&gt;, GoDaddy DNS)"]

    subgraph AppService["Azure App Service (Linux)"]
        WebApp["Next.js 16 web app (standalone)<br/>www.&lt;domain&gt;"]
        DotNet["ASP.NET Core Minimal APIs<br/>.NET 10<br/>api.&lt;domain&gt;"]
    end

    subgraph AsyncCompute["Async Compute"]
        ServiceBus["Azure Service Bus<br/>(Queues)"]
        Functions["Azure Functions<br/>(Consumption Plan)"]
    end

    subgraph RealTime["Real-Time"]
        SignalR["Azure SignalR Service<br/>(Serverless mode)"]
    end

    subgraph Database["Azure SQL Database"]
        SQLServer["SQL Server 2022<br/>Stored Procedures + Query Store<br/>Indexes"]
    end

    subgraph Cache["Cache Layer"]
        Redis["Azure Cache for Redis<br/>(Color-match cache only — see caching-strategy.md)"]
    end

    subgraph SearchLayer["Search"]
        Meili["Meilisearch<br/>(Azure Container Apps, self-hosted)"]
    end

    subgraph Storage["Blob Storage"]
        AvatarBlob["Storage Account<br/>(avatars container, public-read blob)"]
    end

    subgraph AI["AI"]
        DocIntel["Azure AI Document Intelligence<br/>(prebuilt-read: brand-code OCR)"]
    end

    subgraph Security["Azure Security"]
        KeyVault["Key Vault<br/>(Connection strings, secrets)"]
    end

    subgraph Observability["Observability"]
        AppInsights["Application Insights<br/>(via OpenTelemetry — traces/metrics)"]
        SqlInsights["Azure SQL Insights<br/>(Query Store-backed)"]
        SeqHost["Seq<br/>(Structured logs)"]
    end

    subgraph Auth["Authentication"]
        EntraExternal["Microsoft Entra External ID<br/>(User management, OIDC)"]
    end

    Client -->|HTTPS pages| WebApp
    Client -->|HTTPS API calls| DotNet
    Client -->|WebSocket| SignalR

    DotNet -->|Queries| SQLServer
    DotNet -->|GET/SET| Redis
    DotNet -->|Search/index| Meili
    DotNet -->|Upload/read avatars| AvatarBlob
    DotNet -->|OCR one photo, Managed Identity| DocIntel
    DotNet -->|Reads secrets| KeyVault
    DotNet -->|OTel traces/metrics| AppInsights
    DotNet -->|Structured logs| SeqHost
    DotNet -->|OAuth 2.0 / OIDC| EntraExternal
    DotNet -->|Publishes| ServiceBus
    DotNet -->|Hosts hub, negotiate| SignalR

    ServiceBus -->|Triggers| Functions
    Functions -->|Queries| SQLServer
    Functions -->|OTel traces/metrics| AppInsights
    Functions -->|Structured logs| SeqHost
    Functions -->|Pushes completion events| SignalR

    SQLServer -.->|Query Store data| SqlInsights

    style AppService fill:#0078d4
    style AsyncCompute fill:#5c2d91
    style RealTime fill:#ff8c00
    style Database fill:#118dff
    style Cache fill:#f25022
    style SearchLayer fill:#8661c5
    style Storage fill:#00bcf2
    style AI fill:#c239b3
    style Security fill:#7fba00
    style Observability fill:#00b294
    style Auth fill:#744da9
```
