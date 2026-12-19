# Local Setup: What Runs on Your MacBook vs. What Runs in Azure `dev`

Answers: *which platforms run locally (natively, in Docker or through .NET Aspire) on a MacBook Pro, and which ones need a real resource in a dev environment in Azure?*

> **Step 1 of the implementation is this local environment.** Nothing else starts until one command brings up the database, applies the migrations and runs the app on a laptop, **with no Azure subscription, sign-in or resource**. See [Implementation order](#0-implementation-order-local-environment-first).

**Rules adopted:**

1. **Shared non-sensitive defaults come from `appsettings.json`** (committed), including feature flags. `appsettings.Development.json` is gitignored. Azure App Configuration is not used on a laptop.
2. **Tenant settings and local secrets come from .NET User Secrets** (a file outside the repo). The dev Key Vault (`colorly-kv-dev`) is **opt-in**: the app reads it only when `KeyVaultUri` is set.
3. **Azure is needed per feature, not for startup.** Sign-in, OCR and similar integrations use real resources in the Azure `dev` environment when you work on them. When one isn't configured, it is switched off, never faked. There are only two environments, Development and Production; the laptop is not a third one. See [../devops/environments.md](../devops/environments.md).

Companion to [../devops/ide-setup-macos.md](../devops/ide-setup-macos.md) (tools and IDE), [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md) (AppHost topology) and [../infrastructure/secrets-management.md](../infrastructure/secrets-management.md).

**Legend**: ✅ local · 🟡 local with a caveat · ☁️ Azure `dev` resource, only for the features that use it · 🧪 test doubles in automated tests only (never in the running app)

Facts from vendor docs are dated **2026-10-09**. Items marked *(verify)* were not confirmed on a running setup.

---

## 0. Implementation order: local environment first

| Step | What | Needs Azure |
|---|---|---|
| **1** | **Local environment and setup**: both repos, the Aspire AppHost with SQL Server and Flyway in containers, the schema migrating from empty, `scripts/migrate.sh`, and an API and web app that start | No |
| 2 | Integration tests (Testcontainers plus Flyway) that call every procedure | No |
| 3 | PR checks in Azure Pipelines | Azure DevOps only |
| 4 | API skeleton: CQRS slices, Dapper, versioning, errors, health checks, logging | No |
| 5 | Seed the catalog: brands, paints, LAB values | No |
| 6 | First full feature: browse paints and paint detail (adds Meilisearch) | No |
| 7 | Camera color matching | No |
| 8 | Azure `dev` with Terraform, and Entra sign-in | Yes |
| 9 | Recipes and favorite paints | Sign-in |
| 10 | Existences (scanning) and Admin, including catalog import | Sign-in, OCR |
| 11 | Polish, performance, security, production | Yes |

**Step 1 is done when**, on a fresh clone with Docker running and no `az login`: one AppHost run starts SQL Server, Flyway applies every migration and exits successfully, the API answers its health check, and a second run keeps the data and reports the schema up to date.

---

## 1. One-page answer

| Platform / service | Used for | Where it runs for local development | Notes |
|---|---|---|---|
| **SQL Server** | System of record, stored procedures | ✅ Aspire container | 🟡 x86 image emulated on Apple Silicon (ran on 2026-12-16); **Azure SQL Edge is retired**, don't use it (§4). Fallback: shared Azure SQL Basic in `dev` |
| **Flyway** | DB migrations | ✅ container/CLI run by the AppHost | |
| **Redis** | `IDistributedCache` | ✅ Aspire container | |
| **Seq** | Structured logs | ✅ Aspire container | |
| **Meilisearch** | Paint/recipe search | ✅ container | Azure Container Apps hosts it only in deployed envs |
| **Azure Service Bus** | Async queues | 🟡 Service Bus **emulator** via Aspire; the API and Functions get its connection string | Heavy on a Mac (§4). Opt-in alternative: a Basic-tier queue namespace in `dev` with per-developer queue names |
| **Azure Functions** | Queue consumers | ✅ Core Tools (`func`) or Aspire Functions integration *(verify)* | Needs Azurite for host storage |
| **Azure Storage / Blob** | Avatars; Functions host storage | ✅ **Azurite** via Aspire | |
| **Azure Key Vault** | Secrets in deployed environments | ✅ **Not needed locally**: .NET User Secrets | ☁️ Opt-in: set `KeyVaultUri` to read `colorly-kv-dev` with your `az login` identity |
| **Azure App Configuration** | Feature flags | ✅ **Not used locally**: flags come from `appsettings.json` | Deployed dev/prod only ([../architecture/feature-flags.md](../architecture/feature-flags.md#local-development)) |
| **Azure SignalR Service** | Background-job events (async recipe conversion, catalog import progress) | ✅ in-process SignalR when no Azure connection string is set | ☁️ dev instance (Free tier) to test the Azure path; per-developer `ApplicationName` |
| **Application Insights / Azure Monitor** | Traces, metrics | ✅ Aspire dashboard | ☁️ Exported only when a connection string is set |
| **Azure AI Document Intelligence** | OCR for the Existences scanner ("Read code") | ☁️ dev resource (F0 free tier), reached with your `az login` identity, which needs the Cognitive Services User role on it | Built. Created by hand for now: [../devops/azure-dev-resources.md](../devops/azure-dev-resources.md). The endpoint goes in user secrets (`DocumentIntelligence:Endpoint`). "Read code" is off (503) when no endpoint is set; barcode and manual entry still work |
| **Microsoft Entra External ID** | Sign-in, roles | ☁️ **dev tenant** | Built. Needed for signed-in features only; localhost redirect URIs on the dev app registrations |
| **Microsoft Graph** | Role assignment, account deletion | ☁️ dev tenant + Graph app registration | |
| **Google / Apple sign-in** (Phase 2) | Social login | ☁️ configured on the dev tenant | Google Cloud project + Apple Developer account |
| **Next.js frontend** | UI | ✅ `npm run dev` / Aspire `AddNpmApp` | |
| **Web hosting (Azure App Service)** | Deployed web app | Not used locally (`npm run dev`) | Dev at `dev.<domain>`, prod at `www.<domain>`, deployed by the CD pipeline; see [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md) |
| **Playwright** | E2E | ✅ local browsers (against Aspire) and CI against `dev` | |
| **Testcontainers** | Integration tests | ✅ Docker | 🧪 External Azure services are test doubles here |
| **Terraform** | Provision Azure | ☁️ needs an Azure subscription | Creates the `dev` and `prod` environments |
| **CI/CD (Azure Pipelines)** | PR validation (build + unit tests), deploy | Same commands locally (`scripts/test.sh`); real pipelines in the cloud | Required PR check; Prod needs Admin approval |

**Bottom line**

- **Data and runtime plumbing run locally**: SQL Server, Flyway, Redis, Seq, Meilisearch, the Service Bus emulator, Azurite, Functions and the frontend. Start them with one Aspire command.
- **The app starts with no Azure at all.** Browsing, search and color matching work offline once images and packages are downloaded.
- **Sign-in and a few integrations use real Azure `dev` resources**, set up when you build them (step 8 onwards).
- **Faking survives only in automated tests.**

---

## 2. Run locally (Aspire/Docker): the inner loop

| Resource | AppHost | Notes |
|---|---|---|
| SQL Server + Flyway | `AddSqlServer("sql").WithDataVolume().AddDatabase("ColorlyDb")` + a migrate step | Data volume keeps the DB between runs |
| Redis | `AddRedis("cache")` | |
| Seq | `AddSeq("seq").WithDataVolume()` | Serilog sink |
| Meilisearch | `AddContainer("meilisearch", "getmeili/meilisearch", "v1.11")` with a data volume and a generated master key (in the AppHost's user secrets) | Filled from the database when it starts empty; `POST /api/v1/admin/search/reindex` rebuilds it ([../architecture/search-strategy.md](../architecture/search-strategy.md)) |
| Service Bus | `AddAzureServiceBus("servicebus").RunAsEmulator()` | The API sends with `ServiceBusSender` ([../architecture/messaging.md](../architecture/messaging.md)) |
| Blob storage | `AddAzureStorage("storage").RunAsEmulator(azurite => azurite.WithDataVolume())` | Azurite with a data volume, so avatars and brand logos survive a restart (without it every start was an empty Azurite and the saved links broke); avatars ([../architecture/user-avatar-storage.md](../architecture/user-avatar-storage.md)) |
| Functions | `func start` or Aspire's Functions integration | |
| Frontend | `AddNpmApp("web", "../../colorly-web")` | Sibling checkout |
| Dashboard | Automatic (`http://localhost:15888`) | Complements Application Insights in `dev` |

Docker runtime: Docker Desktop is what the docs assume. **OrbStack** or **Colima** are lighter alternatives on a Mac, and Aspire can use Podman. Whichever you pick must also work with Testcontainers.

---

## 3. Optional: Azure `dev` resources

Set up only when working on a feature that needs one. Secret values go in User Secrets, or come from the dev vault if you opt in (below).

| Service | How the app reaches it from a laptop | Access control | Shared-state caveat |
|---|---|---|---|
| **Entra External ID** (dev tenant) | `next-auth` + `Microsoft.Identity.Web` | API: ids in User Secrets, no secret. Web app: client ID and secret in `.env.local` | Localhost redirect URIs only on the dev app registrations ([../auth/authentication-strategy.md](../auth/authentication-strategy.md)) |
| **Microsoft Graph** (dev tenant) | `IIdentityAdmin` implementation using an app registration | Graph permissions scoped narrowly | Role and account changes happen in the dev tenant only |
| **Document Intelligence** | Endpoint in configuration, `az login` identity | Role **Cognitive Services User** | Free-tier quota is shared |
| **SignalR** (dev instance) | `AddAzureSignalR` when a connection string is set | Secret | Set `ApplicationName` per developer ([colorly-web/docs/realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/realtime-signalr.md)) |
| **Application Insights** (dev) | OTel exporter when a connection string is set | Secret | Tag `developer`; never mix with prod ([../observability/telemetry-strategy.md](../observability/telemetry-strategy.md)) |
| **Key Vault** `colorly-kv-dev` | `AddAzureKeyVault` when `KeyVaultUri` is set | Role **Key Vault Secrets User** (read-only). No access to the prod vault | Secrets are shared; developers never write them |

**Signing in on a Mac.** When the app has to authenticate to Azure, use `az login`. The **Azure: Sign in** command of VS Code's Azure Resources extension works for browsing resources, but not as the running app's credential on a Mac that isn't enrolled in Intune: [../infrastructure/secrets-management.md](../infrastructure/secrets-management.md#which-sign-in-the-app-uses-on-a-mac-the-azure-cli-not-the-vs-code-azure-extension).

**Test doubles (🧪) live in test projects only.** `Colorly.Api.Tests` and `Colorly.Api.IntegrationTests` register fakes for secret-backed settings, feature flags (in-memory values), SignalR (in-process hub) and the authentication scheme (locally signed test tokens). The running application has **no** code path that swaps in a fake. An architecture/startup test should fail if a test-only authentication scheme is registered outside the test host.

---

## 4. Apple Silicon (M-series) specifics

1. **Azure SQL Edge is retired** (support ended 2025-09-30); don't use its ARM64 image. Both [../devops/ide-setup-macos.md](../devops/ide-setup-macos.md) and [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md) were corrected accordingly.
2. **SQL Server on a Mac:** there is no native ARM64 SQL Server container. Use `mcr.microsoft.com/mssql/server` under **Docker Desktop with "Use Rosetta for x86_64/amd64 emulation on Apple Silicon" enabled** (Settings → General). QEMU-style emulation is unreliable for SQL Server *(verify on your macOS/Docker versions)*. Expect slower start-up and queries than Intel or Azure.
3. **If local SQL is too slow or flaky:** point the AppHost at a shared **Azure SQL Basic** database in `dev` (`AddConnectionString`). It costs a few dollars a month and removes the biggest emulation pain; the application code is unchanged. Use a per-developer database name or schema so migrations don't collide.
4. **Service Bus emulator** is amd64-only and starts its own SQL Server dependency, so **memory is the constraint** (community reports several GB *(verify)*). Give Docker 12 to 16 GB if you run it. If it's too heavy, switch to an **Azure Service Bus Basic-tier namespace in `dev`** (this design only uses queues, which Basic supports): prefix queue names per developer (for example `dev-<user>-catalog-import`) so a laptop doesn't consume messages meant for the deployed dev Functions, or vice versa.
5. **Test containers:** `Colorly.Api.IntegrationTests` starts SQL Server and Redis via Testcontainers, so they inherit item 2. Run them on demand, not on every save.
6. **Everything else** (Redis, Seq, Meilisearch, Azurite, Flyway) publishes multi-arch images and runs natively.

---

## 5. One-time developer onboarding

To run the app (step 1):

1. Install Docker Desktop, the .NET 10 SDK and Node.js. In Docker Desktop, enable Rosetta (§4).
2. Clone `colorly-api` and `colorly-web` side by side.
3. Run the AppHost. No Azure sign-in, Flyway install or SQL Server install is needed.

Later, to work on signed-in or Azure-backed features:

1. Get added to the **developers** Entra group (managed in Terraform) and to the dev tenant.
2. Put the values you need in User Secrets, or set `KeyVaultUri`, then `brew install azure-cli` and `az login`.
3. Ask a tenant admin to give your test user the `Admin` role if you need it.

---

## 6. What you need in Azure, and when

Nothing is needed to start the app.

| Need | Created by | Needed for |
|---|---|---|
| **Azure subscription** and the **`dev` Terraform environment** | You; `terraform apply` in `infra/terraform/environments/dev` | Deploying, and the optional resources in §3 |
| **Dev external tenant** (Entra External ID) with app registrations and user flow (done); branding and Graph registration (not yet) | Entra admin center (portal) | Sign-in, roles, account erasure |
| **Google Cloud project, Apple Developer account** (Phase 2) | Google/Apple consoles | Social login on the dev tenant |
| **GoDaddy domain + DNS records** | GoDaddy | CNAME and `asuid` TXT records for `www`, `dev`, `api`, `api-dev` (and `login` in Phase 2), per [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md) |
| **GitHub + Azure Pipelines** | You | CI/CD |

---

## 7. Suggested run profiles

| Profile | Local containers | Azure `dev` | Use for |
|---|---|---|---|
| **Lite** | SQL, Flyway, Redis, API, Seq, web | None (Entra dev tenant for signed-in features) | Most feature work, handlers, endpoints, UI |
| **Search** | Lite + Meilisearch | same | Search slices |
| **Async** | Lite + Service Bus emulator + Azurite + Functions | same | Queue messaging (heaviest on a Mac) |
| **Realtime** | Lite + Service Bus emulator + Functions | Optional: SignalR | Async recipe conversion, catalog import progress |
| **Cloud-light** | API + web only | + shared Azure SQL (`dev`), Service Bus (`dev`) | Weak laptop or emulation problems |

Read a `Profile` setting in the AppHost (`dotnet run --project Colorly.AppHost -- --profile async`) and only add heavy resources when their profile is active, using `WithExplicitStart()` for the rest.

---

## 8. Resource sizing on the MacBook Pro

- **Docker memory:** Lite roughly 4 to 6 GB; Async 12 to 16 GB *(community ranges, not measurements)*.
- **Disk:** images and volumes for SQL Server, Seq, Meilisearch, the Service Bus emulator and Azurite add up; allow tens of GB.
- **Network:** needed to download images and packages. After that the app starts and browses offline; signed-in features need the dev tenant.
- **Rosetta:** enable it in Docker Desktop (and OrbStack, if used).

---

## 9. Open items to verify in the first setup spike

1. How slow the stored procedures run under emulation. (SQL Server and Flyway themselves ran on Apple Silicon on 2026-12-16.)
2. Service Bus emulator memory and start-up time, and whether the emulator works end to end; otherwise move to the Basic-tier namespace in `dev`.
3. When opting in to Azure resources: `az` is found on the `PATH` of the API process when started by C# Dev Kit (F5) and by the AppHost.
4. SignalR `ApplicationName` isolation behavior on the Free tier, and its connection/message limits.
5. Free-tier terms for the external tenant and Application Insights ingestion, and the exact Graph permissions role assignment needs.
6. Whether the dev Azure resources can be stopped or scaled down when idle to save cost.
7. Aspire Functions integration vs. running `func` yourself.
