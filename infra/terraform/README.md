# Terraform: the dev environment

What is in here and how to use it. The design (why Terraform, the module list, the two environments) is in
[docs/infrastructure/terraform-strategy.md](../../docs/infrastructure/terraform-strategy.md); the plan for the first
cloud environment is in the project notes. **Applied to Azure `dev` on 2026-12-22 (Azure CAF naming):** 30 resources live in `colorly-dev`
(`asp-colorly-dev-mxc-001`, `app-colorly-api-dev-mxc-001`, `app-colorly-web-dev-mxc-001`, `func-colorly-dev-mxc-001`,
`kv-colorly-dev-mxc-001`, `sbns-colorly-dev-mxc-001`, `stcolorlymediadev001`, `stcolorlyfuncdev001`,
`log-colorly-dev-mxc-001`, `appi-colorly-dev-mxc-001`, `budget-colorly-dev-001` in Mexico Central;
`sql-colorly-dev-scus-001` / `sqldb-colorly-dev-001` in `southcentralus`; state in `stcolorlytfstatedev001`;
existing `colorly-docint-dev` in `eastus`). `enable_secret_references = true` is active with all Key Vault secrets populated.

```
infra/terraform/
  bootstrap-dev.sh        one-time: registers the Azure providers, creates the state storage (dry run by default)
  modules/                one folder per resource type (monitor, key-vault, sql-database, app-service, web-app,
                          functions, service-bus, avatar-storage, dns-zone, custom-domain, budget)
  environments/dev/       the dev environment: composes the modules, one state file (dev.tfstate)
  environments/prod/      empty until production
```

## What dev creates (about 29 resources, region Mexico Central)

| Resource | Notes |
|---|---|
| Log Analytics workspace and Application Insights | Ingestion capped at 0.1 GB a day, so logs cannot run up a bill |
| Key Vault | Azure RBAC, soft delete 7 days, no purge protection in dev |
| Azure SQL server and database `ColorlyDb` | Basic tier, Microsoft Entra sign-in only (no SQL password exists), 7-day restore window. Its firewall lets in only the apps' own outbound addresses |
| Alerts (7) | Emails for server errors, slow answers, many refused requests, a busy server, and a busy or filling database |
| Service Bus namespace (Basic) | Queues `catalog-import` and `recipe-conversion` |
| Storage account | Private containers `avatars` and `brand-logos`, which the API serves through its media route, and `project-photos`, which only the owner of a project can read |
| One Linux App Service plan (B2 in dev) | Hosts the apps below, so one plan pays for all |
| API web app, web app, Functions app | System-assigned managed identities; HTTPS only, TLS 1.2 |
| Role assignments (12) | Identities only, no keys: Key Vault Secrets User, Storage Blob Data Contributor, Service Bus Data Sender and Receiver, Cognitive Services User on the existing Document Intelligence |

Optional, each behind a variable: the DNS zone, hostnames
and free certificates (`domain_name`), and the monthly budget with alerts (`alert_emails`; `budget_amount` is US$40 in dev).

Not created on purpose: Meilisearch (dev searches with SQL to stay in budget), Redis and SignalR (the code does not use
them), App Configuration (flags come from `appsettings.json`), Document Intelligence (it exists by hand in eastus; the
environment only reads it and grants the API access), the Entra tenant and its app registrations.

## Running it (Eduardo approves each step; nothing here runs by itself)

1. `az login`, then `./infra/terraform/bootstrap-dev.sh` to see what it would do, and `--apply` to do it. It prints the
   contents of `backend.hcl`.
2. In `environments/dev`: copy `backend.hcl.example` to `backend.hcl` and `secrets.auto.tfvars.example` to
   `secrets.auto.tfvars` and fill them in (both are ignored by git: they hold identifiers and an email).
3. `export ARM_SUBSCRIPTION_ID=$(az account show --query id -o tsv)`, then
   `terraform init -backend-config=backend.hcl` and `terraform plan`. Read the plan, and its cost, before any `apply`.
   A brand-new environment needs `sql_allow_azure_services = true` for its first apply, because the apps' addresses are
   not known before the apps exist. Remove it and apply again.
4. After the first apply, create the database users once, as the Entra admin of the SQL server (names are in the
   `managed_identity_names` output), then run Flyway:
   ```sql
   CREATE USER [<name>] FROM EXTERNAL PROVIDER;
   ALTER ROLE db_executor ADD MEMBER [<name>]; -- stored procedures only, no direct access to tables
   ```
5. Create the secrets in Key Vault (`auth-secret`, `entra-web-client-secret`, the five `graph-*` values), then set
   `enable_secret_references = true` and apply again, so the apps' settings point at them.

Costs (rough, verify against current prices): B2 plan about US$26 a month, SQL Basic about US$5, everything else cents
at this volume. The azurerm provider cannot create SQL's free serverless offer, so the database is Basic.

## Cloudflare

Cloudflare's free plan can stand in front of `dev`, `api-dev` and `landing-dev`: it stops floods before they reach the apps and hides the apps' addresses. The zone's settings live in Cloudflare; what Azure needs is in `environments/dev/cloudflare.tf`, off until `behind_cloudflare = true`.

Order matters. Turning it on before the nameservers change locks everyone out.

1. **In Cloudflare** (its CLI, `cf`, or the dashboard): add the zone on the Free plan and copy the records: the three `CNAME`s, proxied, and the three `asuid.*` `TXT`s. Settings: SSL mode *Full (strict)*, always HTTPS, TLS 1.2 or newer, browser cache *respect existing headers*, and off: email obfuscation, Rocket Loader, Bot Fight Mode and Web Analytics' automatic script (they change pages or block the pipelines).
2. **At the registrar**: replace the four Azure nameservers with Cloudflare's two. Cloudflare shows the zone as *active* when it sees them.
3. **The certificate.** Azure renews its free one only when the name points straight at the app, so behind Cloudflare the apps need a Cloudflare origin certificate (`*.<domain>` and `<domain>`, 15 years, free). Make its key and request on your own computer, have Cloudflare sign it, and upload both together. The key goes in no repository and not in the state:
   ```bash
   az webapp config ssl upload -g colorly-dev -n <any app of the plan> --certificate-file origin.pfx \
     --certificate-password "$PFX_PASSWORD" --certificate-name cloudflare-origin
   ```
4. **Here**: `behind_cloudflare = true` in `terraform.tfvars`, plan, apply. The apps then answer only Cloudflare's addresses and show the new certificate. Deployments are not affected: they use each app's `scm` site.

The API needs nothing: it already reads the visitor's address from Cloudflare's header, and only when the request comes from Cloudflare ([rate-limiting-and-cors.md](../../docs/architecture/rate-limiting-and-cors.md)). To go back, set `behind_cloudflare = false`, apply, then restore the Azure nameservers (`terraform output`).

## To confirm on the first deployment

These could not be tested without Azure:

- `ConnectionStrings__avatars` is the account's blob endpoint, which the Aspire storage client accepts with a managed
  identity; if the API cannot find its containers, this is the place to look.
- The Service Bus connection is the namespace's host name, with the identity's Sender and Receiver roles.
- The Functions app reaches its host storage with its managed identity on a dedicated plan; the three storage roles
  are in the `functions` module.
- Flyway needs a way into an Entra-only database from the pipeline (the pipeline's identity as the Entra admin, or a
  group it belongs to).
- The `azurerm_app_service_*` hostname and certificate resources on Linux apps, on the first domain pass.
- Quota and prices in Mexico Central for B2 and SQL Basic; `location` is one variable if eastus has to be the fallback.
