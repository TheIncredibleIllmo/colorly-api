# Infrastructure as Code: Terraform

Resolves pendings #2 ("Terraform for azure resources").

## Why Terraform over ARM/Bicep

Bicep is the "native" Azure IaC option, but Terraform is the explicit ask, and it has a real advantage here: this project already spans multiple concerns that benefit from Terraform's module ecosystem and state-diffing workflow — Service Bus, SQL, App Service, SignalR, Functions, Key Vault, Entra External ID app registrations — and `terraform plan` gives a reviewable diff before every apply, which matters once Azure Pipelines is driving deploys unattended (see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md)).

`infra/` lives inside the **`colorly-api`** repo (see [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)), not a separate repo — every resource this module set provisions (App Service, SQL, Service Bus, SignalR, Functions, Key Vault, App Configuration) supports the backend, **and also the frontend's hosting**: the Next.js web app runs on Azure App Service too (see [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md)), so its web app, app settings (with Key Vault references) and custom domain are provisioned here, even though its code lives in `colorly-web`. The web repo's pipeline only deploys code to those apps.

## Module layout

```
infra/
  terraform/
    modules/
      app-service/          # Linux App Service plan + the API web app (api.<domain> / api-dev.<domain>)
      web-app/              # Next.js web app on the same plan: Node runtime, `node server.js` startup, app settings incl. Key Vault references, www.<domain> / dev.<domain>
      custom-domain/        # Custom hostname binding + free managed certificate + HTTPS-only/TLS 1.2 for every hostname (api, api-dev, www, dev). DNS records stay in GoDaddy (created by hand); see devops/hosting-and-domain.md
      sql-database/         # Azure SQL Database + firewall rules + AAD admin
      service-bus/           # Namespace + queues (recipe-conversion, catalog-import)
      functions/             # Function App (Consumption plan) + storage account
      signalr/               # Azure SignalR Service (Serverless mode)
      redis/                 # Azure Cache for Redis
      search/                # Self-hosted Meilisearch container (Azure Container Apps) — see docs/architecture/search-strategy.md
      avatar-storage/        # Storage account + 'avatars' blob container (public-read, LRS) — see docs/architecture/user-avatar-storage.md; deliberately separate from functions/'s storage account
      document-intelligence/ # Azure AI Document Intelligence (OCR for the Existences scanner's \"Read code\") — F0 in dev; API Managed Identity gets Cognitive Services User — see docs/architecture/existences.md
      key-vault/             # Key Vault + access policies
      app-configuration/     # Azure App Configuration + Feature Management (feature flags)
      monitor/                # Application Insights + Log Analytics workspace
      networking/            # VNet integration, private endpoints (post-MVP hardening)
    environments/
      dev/        main.tf, terraform.tfvars
      prod/       main.tf, terraform.tfvars
```

One module per Azure resource type, one environment folder per environment — two environments: `dev` and `prod` (see [../devops/environments.md](../devops/environments.md) for why there is no `staging`). Environments share modules but have independent state files and can be sized differently (dev: Basic/Free SKUs, prod: Standard/Premium where it matters, e.g. Redis and SQL). `dev` is both the shared environment developers' laptops talk to (Key Vault, SignalR, Application Insights, the dev Entra tenant) and the deployed pre-production environment that CI deploys to and runs E2E against before the manual prod approval. Load/perf testing stays out of scope for MVP.

## State management

- Remote state in an Azure Storage Account container (`terraform-state`), one blob per environment, with state locking via the storage account's native blob lease (Terraform's `azurerm` backend supports this natively — no separate DynamoDB-style lock table needed like on AWS).
- The state storage account itself is the one resource created manually (or via a bootstrap script) outside Terraform, since Terraform can't safely manage the backend it depends on.

## Example: core module skeleton

```hcl
# infra/terraform/modules/sql-database/main.tf
resource "azurerm_mssql_server" "this" {
  name                         = "colorly-sql-${var.environment}"
  resource_group_name          = var.resource_group_name
  location                     = var.location
  version                      = "12.0"
  minimum_tls_version          = "1.2"
  azuread_administrator {
    login_username = var.aad_admin_login
    object_id      = var.aad_admin_object_id
  }
}

resource "azurerm_mssql_database" "this" {
  name           = "ColorlyDb"
  server_id      = azurerm_mssql_server.this.id
  sku_name       = var.environment == "prod" ? "S2" : "Basic"
  zone_redundant = false
}
```

```hcl
# infra/terraform/environments/dev/main.tf
module "sql" {
  source              = "../../modules/sql-database"
  environment         = "dev"
  resource_group_name = azurerm_resource_group.this.name
  location            = var.location
  aad_admin_login     = var.aad_admin_login
  aad_admin_object_id = var.aad_admin_object_id
}

module "service_bus" {
  source              = "../../modules/service-bus"
  environment         = "dev"
  resource_group_name = azurerm_resource_group.this.name
  location            = var.location
  queue_names         = ["recipe-conversion", "catalog-import"]
}
```

## Least-privilege database access: Managed Identity, not the AAD admin

`azuread_administrator` on the SQL Server (above) is the *ops/DBA* identity — used for migrations and manual troubleshooting, never the identity the running API authenticates as. The API connects via the App Service's own **system-assigned managed identity**, mapped to a contained database user with `EXECUTE`-only permissions — no direct table access, matching the stored-procedure-only data access pattern already established (see ["Soft-delete filtering" in schema.md](../database/schema.md#soft-delete-filtering-query-the-views-not-the-tables)):

```hcl
# infra/terraform/modules/app-service/main.tf
resource "azurerm_linux_web_app" "api" {
  # ...
  identity {
    type = "SystemAssigned"
  }
}
```

```hcl
# infra/terraform/modules/sql-database/main.tf — runs once, after both the web app's
# managed identity and the database exist, via the AAD admin's own permissions
resource "null_resource" "grant_app_identity" {
  depends_on = [azurerm_mssql_database.this, var.app_service_identity_name]

  provisioner "local-exec" {
    command = <<-EOT
      sqlcmd -S ${azurerm_mssql_server.this.fully_qualified_domain_name} -d ColorlyDb -G -Q "
        CREATE USER [${var.app_service_identity_name}] FROM EXTERNAL PROVIDER;
        ALTER ROLE db_executor ADD MEMBER [${var.app_service_identity_name}];
      "
    EOT
  }
}
```

`db_executor` is a custom database role (created once in `V1__initial_schema.sql`, granted `EXECUTE` on the schema, nothing else) rather than the built-in `db_datareader`/`db_datawriter` — the app never runs an ad-hoc `SELECT`/`INSERT` against a table directly, only stored procedures, so it needs no table-level grants at all:

```sql
CREATE ROLE db_executor;
GRANT EXECUTE ON SCHEMA::dbo TO db_executor;
```

The connection string itself becomes `Authentication=Active Directory Managed Identity` with no password — nothing to rotate, nothing to leak into a log, and it's the same managed identity already needed for Key Vault access, so this is one identity doing double duty, not a new credential to provision.

## Backup & disaster recovery

Azure SQL Database backs up automatically regardless of configuration, but the retention window and geo-redundancy are decisions, not defaults to leave unexamined:

```hcl
# infra/terraform/modules/sql-database/main.tf
resource "azurerm_mssql_database" "this" {
  # ... (above)
  short_term_retention_policy {
    retention_days = var.environment == "prod" ? 35 : 7   # PITR window
  }
  storage_account_type = var.environment == "prod" ? "GeoZone" : "Local"   # geo-redundant backups, prod only
}
```

`dev` keeps the minimum 7-day PITR window and locally-redundant backup storage (cheaper, and losing it is an inconvenience, not an incident — `dev` is a shared development and pre-prod environment, not a system of record); `prod` gets the maximum 35-day window and geo-redundant storage, so a regional Azure outage doesn't also take out the backups.

### Restore drill

Settings alone do not prove that a backup works, so restore one every three months: copy the database to a new name on the same server, compare it, delete the copy.

```bash
az sql db restore -g <group> -s <server> -n <database> --dest-name sqldb-restore-test --time <a UTC time in the last 7 days>
# compare the row counts, the objects and the newest row of flyway_schema_history with the original
az sql db delete -g <group> -s <server> -n sqldb-restore-test
```

| Date | Database | Took | Result |
|---|---|---|---|
| 2026-12-23 | dev, as it was 30 minutes earlier | 2 minutes | Same rows in every table, same objects, same migration version |

## Health check integration

The `app-service` module sets `health_check_path` on the `azurerm_linux_web_app` resource to `/health/live`, so App Service automatically evicts an unresponsive instance from load-balancer rotation instead of continuing to route traffic to it — see [../observability/health-checks.md](../observability/health-checks.md) for the full liveness/readiness split and why it's `/health/live` specifically, not `/health/ready`.

## CI/CD integration

`terraform plan` runs on every pull request that touches `infra/terraform/**` as an Azure Pipelines stage, posting the plan as a PR comment for review; `terraform apply` runs only on merge to `main`, gated by a manual approval for the `prod` environment specifically (`dev` applies automatically). Full pipeline definition: [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md).

## Updated Azure resource topology

The original doc's "Azure Resource Architecture" diagram is superseded by [../../diagrams/azure-infrastructure.md](../diagrams/azure-infrastructure.md), which adds Service Bus, Functions, SignalR, and Entra External ID (replacing Azure AD B2C) to the picture — every box in that diagram maps 1:1 to a Terraform module above.

## Developer access to `dev`

The `dev` environment module also creates an Entra security group (`colorly-developers`) and grants it **read-only** data-plane roles on the dev resources only: Key Vault Secrets User and Monitoring Reader on the dev Application Insights, plus **Cognitive Services User** on the dev Document Intelligence resource (so a laptop can run the Existences OCR with the developer's `az login` identity, no key). No App Configuration role is needed: a laptop reads configuration and feature flags from `appsettings.json` and User Secrets, and only the deployed App Services' Managed Identities get **App Configuration Data Reader** on their own environment's store. Laptops authenticate with `az login` (the Azure CLI credential is the one `DefaultAzureCredential` can use on a Mac, see [secrets-management.md](secrets-management.md)), so there are no shared credentials to rotate, and nothing in this group has any role on `prod`. See [../local-setup/local-development-platforms.md](../local-setup/local-development-platforms.md).

## Secrets

No secret ever lives in a `.tfvars` file committed to the repo. Connection strings, admin passwords, and API keys are written to Key Vault by Terraform (`azurerm_key_vault_secret`) using values pulled from Azure Pipelines variable groups (themselves backed by Key Vault) — Terraform provisions the *shape* of secret storage, not the secret values checked into source control. One vault per environment (`colorly-kv-dev`, `colorly-kv-prod`) — see [secrets-management.md](secrets-management.md) for how the running API actually reads these at startup, and how local development handles the equivalent secrets without any Key Vault access at all. This now includes the Meilisearch master key (see [search-strategy.md](../architecture/search-strategy.md)) — provisioned and stored the same way as every other secret, not a special case.

## Cost note on the two newest modules

`search/` and `avatar-storage/` were both sized specifically to avoid growing the Azure bill: Meilisearch runs as the smallest viable Azure Container Apps SKU (0.25 vCPU/0.5Gi, no autoscale-to-many) rather than AKS, and the avatar storage account uses locally-redundant Hot-tier Blob Storage with no CDN in front — see the cost comparison tables in [search-strategy.md](../architecture/search-strategy.md#infrastructure-self-hosted-container-no-managed-azure-offering) and [user-avatar-storage.md](../architecture/user-avatar-storage.md#access-private-storage-read-through-the-api) for the alternatives considered and why each was passed over.

## What is written so far

The first environment, `dev`, is in [infra/terraform](../../infra/terraform/README.md): the modules it uses, the one-time
bootstrap script, what it creates and costs, and the steps to run it. It differs from the layout above in a few ways,
all chosen for a US$40 monthly budget (B2 plan): one App Service plan hosts the API, web and Functions apps; no Meilisearch, Redis
or SignalR in dev; SQL is Basic with Entra-only sign-in; the storage containers are private (the API serves media); there
is no `app-configuration` module because the code reads its flags from `appsettings.json`; and `dns-zone` and `budget`
modules were added.

