# Environments: Development and Production (no Stage for the MVP)

Decision: the application, front end and back end, has exactly **two environments**: **Development** and **Production**. There is no `staging`. Earlier drafts of the docs described three (`dev`, `staging`, `prod`); every reference has been collapsed to two, and this doc is the single place that defines them.

## The two environments

| | **Development** (`dev`) | **Production** (`prod`) |
|---|---|---|
| Purpose | Day-to-day development (from a laptop) **and** the shared, deployed pre-production environment. It is where automatic deploys land, where Playwright E2E runs, and where manual QA happens | Real users |
| Where the API runs | Locally (Aspire) *or* the deployed Azure App Service `colorlyb-api-dev` | Azure App Service `colorlyb-api-prod` |
| Where the web app runs | `npm run dev` locally, and Azure App Service `colorlyb-web-dev` at `https://dev.<domain>` | Azure App Service `colorlyb-web-prod` at `https://www.<domain>`, deployed only by the pipeline after Admin approval |
| `ASPNETCORE_ENVIRONMENT` | `Development` (local **and** the deployed dev App Service) | `Production` |
| Terraform folder / state | `infra/terraform/environments/dev` | `infra/terraform/environments/prod` |
| Azure DevOps environment | `dev`: automatic deploys | `prod`: **manual approval** |
| Key Vault | `colorlyb-kv-dev` | `colorlyb-kv-prod` |
| Entra External ID | **Dev** external tenant | **Prod** external tenant (separate tenant, separate app registrations) |
| Azure SQL | Basic tier, 7-day PITR, locally-redundant backups | Standard or higher, 35-day PITR, geo-redundant backups |
| Data | Disposable, seeded; never a copy of prod PII | Real |

**"Local" is not a third environment.** A laptop runs the `Development` configuration. Shared defaults, including feature flags, come from `appsettings.json`; tenant settings and secrets come from .NET User Secrets, and the dev Key Vault is opt-in. Nothing in Azure is needed to start. Sign-in and other integrations use the shared **Azure `dev`** resources when you work on them, as described in [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md). Only the data stores and brokers that run happily in containers (SQL Server, Redis, Seq, Meilisearch, Service Bus emulator, Azurite) stay local. Azure App Configuration is read only by the deployed App Services.

### Naming across tools

| Tool | Development | Production |
|---|---|---|
| ASP.NET Core | `Development` | `Production` |
| Terraform / Azure DevOps / Key Vault suffix | `dev` | `prod` |
| Hostnames (GoDaddy DNS) | `dev.<domain>`, `api-dev.<domain>` | `www.<domain>`, `api.<domain>` (see [hosting-and-domain.md](hosting-and-domain.md)) |
| Flyway target | `SQL_CONNECTION_STRING_DEV` | `SQL_CONNECTION_STRING_PROD` |
| `NEXT_PUBLIC_API_URL` | Baked in at build time: `https://api-dev.<domain>` | Baked in at build time: `https://api.<domain>` (the web app is built once per environment from the same commit) |

Because the deployed dev App Service runs as `Development`, code gated on `IsDevelopment()` also runs there. That is acceptable (it only affects things like the OpenAPI/Scalar UI), but the **developer exception page must never be enabled**: the app already uses `GlobalExceptionHandler` in every environment. Do not add environment-specific branches that change behavior in ways the `Production` build wouldn't have (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)). Build once, deploy the same artifact to both.

## Pipeline flow with two environments

```
PR:     colorlyb-*-ci: build + unit tests (API: + format and architecture tests; web: + lint, typecheck, production build); Terraform plan if infra changed
main:   colorlyb-*-cd: versioned build → API integration tests
        → Deploy Dev  (Terraform apply dev → deploy API → Flyway migrate → health + version check; web: AzureWebApp@1 to colorlyb-web-dev at dev.<domain>)
        → Playwright E2E against Dev (web pipeline, triggered by the API dev deploy and by web changes)
        → manual approval on the `prod` Azure DevOps environment
        → Deploy Prod (Terraform apply prod → deploy API → Flyway migrate → health gate)
        → Deploy Web Prod (rebuilt with the prod API URL → AzureWebApp@1 → smoke + version check → tag), approved by the Admin like the API
```

Full definition: [ci-cd-strategy.md](ci-cd-strategy.md). Required PR checks, protected `main` and the Admin approval on `prod`: [branch-protection-and-approvals.md](branch-protection-and-approvals.md). Build versions: [versioning.md](versioning.md).

## Do we need a Stage environment for this MVP? No

**Recommendation: don't add one.** Development already plays the pre-production role, so a second shared environment would mostly duplicate cost and upkeep.

Why it is not needed now:

- **Dev is already a real deployed environment.** The same pipeline, Terraform modules, Flyway migrations, health gate and Playwright suite run against it before every production deploy. A stage would run the identical checks a second time.
- **Cost and maintenance.** A third set of Azure resources, a third Key Vault, a third Entra tenant (or a shared one with all the isolation problems that brings), another web app, hostnames and certificates, and another set of Google/Apple/Graph registrations in Phase 2. For a hobby-scale MVP that is a lot of surface for little extra safety.
- **Small blast radius.** Few users, small team, rollback is a redeploy of the previous artifact.
- **Realism gain is small.** The usual argument for Stage is "prod-like configuration and data". With a Basic-tier dev database, a Stage would not be truly prod-like either unless you paid for prod SKUs.

What you give up, and the cheap mitigations that replace it:

| Risk without Stage | Mitigation |
|---|---|
| A migration that works on a small dev database fails or locks on prod | Backward-compatible expand/contract migrations ([../database/migration-strategy.md](../database/migration-strategy.md)); paired rollback scripts; take a manual PITR checkpoint before a risky production migration; test heavy migrations against a restored copy of prod in a scratch database |
| Config drift between dev and prod (SKUs, app settings, Key Vault names) | Same Terraform modules for both; only `terraform.tfvars` differs. Keep the differences listed in the table above, and review `terraform plan` output for prod on every infra PR |
| Prod-only failures (auth tenant, custom domain, CORS origin, web app settings) | A short post-deploy **smoke check** in the prod stage: `/health/ready`, one anonymous public read (e.g. `GET /api/paints`), and a manual login check the first few times |
| Untested feature exposure | Ship dark behind feature flags ([../architecture/feature-flags.md](../architecture/feature-flags.md)), and turn them on in prod after a check |
| Rolling back a bad release | Redeploy the previous artifact (keep the last few build artifacts). The web app is rolled back by redeploying the previous version (redeploy the previous zip, or swap back a deployment slot where the plan tier has them). Never roll back a schema change by script alone, which is why the migrations are expand/contract |
| Load or performance surprises | Out of scope for MVP; the docs already state Stage was never for load testing |

**Add a Stage when any of these becomes true:**

1. Paying customers or data you cannot afford to lose, so a bad release has a real cost.
2. Destructive or long-running migrations become routine.
3. More than a couple of people deploy, and Development is constantly unstable for the others.
4. You need a prod-like environment for load, performance or compliance testing.
5. A production incident traced to something only a prod-like environment would have caught.

**Cheapest way to add one later**, in order of effort:

1. An **App Service deployment slot** on the production plan used as a staging slot (deploy, smoke test, swap). Slots require a plan tier above Basic *(verify tier and pricing)* and share the plan's compute. This gives pre-swap warm-up and instant swap-back without a whole second environment.
2. A full third environment: copy `environments/dev` to `environments/staging`, add a `DeployStaging` stage between Dev and Prod, a second web app and hostnames, a separate Key Vault and Entra tenant. This is the shape the earlier docs described.

## Parity checklist (review before every production release)

- Same Terraform modules; the only differences are SKUs, names and `terraform.tfvars`.
- Same app settings keys in both; secrets exist in both Key Vaults.
- Same Flyway migrations (Dev ran them first).
- Feature flags that the release depends on exist in the prod App Configuration store.
- The prod web build was built with `NEXT_PUBLIC_API_URL=https://api.<domain>` and the dev build with the dev URL; web app settings and Key Vault references exist in each (see [hosting-and-domain.md](hosting-and-domain.md)).
- Prod Entra tenant has the redirect URIs and branding that dev has.
