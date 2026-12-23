# Secrets Management: Azure Key Vault (+ local dev)

Companion to [terraform-strategy.md](terraform-strategy.md)'s Secrets section (which covers *provisioning* — Terraform never writes a secret value from a committed file) and [ci-cd-strategy.md](../devops/ci-cd-strategy.md)'s Secrets section (which covers the *pipeline* — how a secret gets from Key Vault into a running deploy). This doc covers the two things neither answers: how the running API actually *reads* a secret at runtime, and what a developer does on their own machine, where there's no Managed Identity to authenticate with.

## One Key Vault per environment

Two environments, two vaults — `colorly-kv-dev` and `colorly-kv-prod` — each provisioned by the same `key-vault` Terraform module (see [terraform-strategy.md](terraform-strategy.md#module-layout)), instantiated once per `environments/{dev,prod}` folder (see [../devops/environments.md](../devops/environments.md)). No secret is ever shared across environments; a prod database connection string cannot leak into a dev deploy or a developer's laptop because it's never in the dev vault to begin with.

## Runtime consumption: the API reads Key Vault directly

The API doesn't receive secrets as pipeline-injected environment variables — it reads them from Key Vault itself, on startup, via `Azure.Extensions.AspNetCore.Configuration.Secrets`:

```csharp
// Program.cs
// Deployed environments set KeyVaultUri as an app setting (Terraform). On a laptop it is unset, so nothing
// in Azure is needed to start. It is never committed.
var vaultUri = builder.Configuration["KeyVaultUri"];
if (!string.IsNullOrWhiteSpace(vaultUri))
    builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());
else if (builder.Environment.IsProduction())
    throw new InvalidOperationException("KeyVaultUri must be set in Production.");
```

`DefaultAzureCredential` resolves to the App Service's **system-assigned Managed Identity** in Azure (and to the developer's Azure CLI sign-in on a laptop, see below) — the same identity already granted `db_executor` role membership for SQL access (see [terraform-strategy.md](terraform-strategy.md#least-privilege-database-access-managed-identity-not-the-aad-admin)). One identity, two jobs: authenticate to SQL, and read Key Vault secrets. Nothing new to provision, and no client secret or connection string is ever needed to *reach* Key Vault itself — that would just be a secret protecting other secrets.

Key Vault secret names use `--` where `IConfiguration` expects `:`, since Key Vault doesn't allow colons in secret names — `AddAzureKeyVault` translates automatically:

| Key Vault secret name | `IConfiguration` key |
|---|---|
| `ConnectionStrings--ServiceBus` | `ConnectionStrings:ServiceBus` |
| `Authentication--ClientSecret` | `Authentication:ClientSecret` |

Plain (non-secret) configuration is different: locally it comes from `appsettings.json` and User Secrets, not from Azure App Configuration; see "Local development" below.

## Local development: nothing in Azure is required to start

The rule on a laptop: **shared non-sensitive defaults come from `appsettings.json`, tenant settings and secrets come from .NET User Secrets, and the dev Key Vault is opt-in.** `appsettings.Development.json` is gitignored, because the repo is public.

| Kind of value | Local source | Example |
|---|---|---|
| Shared non-sensitive defaults, including feature flags | `appsettings.json` (committed) | `FeatureManagement`, Seq URL, CORS origins |
| Tenant and resource identifiers | .NET User Secrets | `Entra:TenantId`, `Entra:ClientId` |
| Connection strings for local containers | Injected by the .NET Aspire AppHost | SQL Server, Redis, Service Bus emulator, Azurite |
| Secrets, only for the Azure-backed feature you're working on | .NET User Secrets | Entra client secret, SignalR connection string |
| Shared dev secrets, opt-in | `colorly-kv-dev`, after setting `KeyVaultUri` | The same secrets, without copying them by hand |

An integration with no configuration is switched off (no Azure Monitor exporter, no Azure SignalR, no OCR, no sign-in), not replaced by a fake. Each registration checks for its own setting.

```bash
cd Colorly.Api
dotnet user-secrets init                                  # once per project; Colorly.Api already has its id
dotnet user-secrets set "Authentication:ClientSecret" "<value>"

# opt in to the shared dev vault (needs `az login`)
dotnet user-secrets set "KeyVaultUri" "https://colorly-kv-dev.vault.azure.net/"
```

User secrets are written to `~/.microsoft/usersecrets/<UserSecretsId>/secrets.json`, **outside the repo**. VS Code users can open the file with right-click → **Manage User Secrets** (C# Dev Kit). With the vault on, a vault value beats a same-named user secret, because the vault provider is added later; to make a personal override win, call `builder.Configuration.AddUserSecrets<Program>()` again after `AddAzureKeyVault` in `Development` only.

Azure App Configuration is **not** used on a laptop (see [../architecture/feature-flags.md](../architecture/feature-flags.md#local-development)); it is read only by the deployed App Services.

### Which sign-in the app uses on a Mac: the Azure CLI, not the VS Code Azure extension

This applies only when you opt in to an Azure resource. A laptop has no Managed Identity, so `DefaultAzureCredential` tries the developer tools it knows about, in order. Checked against Microsoft's documentation in December 2026, this is what works on a MacBook running the API from VS Code with C# Dev Kit:

| Credential in the chain | Works on a Mac? | Why |
|---|---|---|
| `VisualStudioCredential` | No | Visual Studio doesn't exist on macOS ([../devops/ide-setup-macos.md](../devops/ide-setup-macos.md)) |
| `VisualStudioCodeCredential` (the **Azure: Sign in** of VS Code's Azure Resources extension) | **Not on an unmanaged Mac** | This credential goes through the operating system's authentication broker and needs the extra `Azure.Identity.Broker` package. macOS has no built-in broker; it comes with **Company Portal** on Intune-enrolled Macs ([Microsoft docs](https://learn.microsoft.com/en-us/dotnet/azure/sdk/authentication/local-development-broker), [broker requirements](https://learn.microsoft.com/en-us/entra/msal/dotnet/acquiring-tokens/desktop-mobile/macos-broker-dotnet-sdk)). On a managed Mac it may work; not tested here. |
| `AzureCliCredential` (`az login`) | **Yes** | Runs `az account get-access-token` as a child process; nothing to install in the app, no broker, no device management |
| `AzureDeveloperCliCredential` (`azd auth login`) | Yes | An alternative if someone already uses `azd`; not needed |

So the supported path is: **install the Azure CLI and run `az login`**. A sign-in made in VS Code's integrated terminal is the same CLI sign-in, so everything can happen inside VS Code. The Azure Resources extension is still useful for browsing the vault and other resources, but it doesn't hold or emulate a vault: the secrets stay in Azure.

Set `AZURE_TOKEN_CREDENTIALS=dev` in the API's `launchSettings.json` (Development profile) so the chain skips the Azure-hosted credentials (environment, workload identity, managed identity) and fails fast with a clear message when `az login` has expired, instead of first timing out on the managed identity probe. *(Verify in the setup spike: that `az` is on the `PATH` of a process started by C# Dev Kit and by the AppHost. VS Code on macOS reads the login shell's environment, so a Homebrew install in `/opt/homebrew/bin` is normally found.)*

Access is granted per person, not by sharing a secret:

- Developers get the **Key Vault Secrets User** role (read-only) on **`colorly-kv-dev` only**, assigned through an Entra group managed in Terraform. They have no access to `colorly-kv-prod`, and no one writes secrets from a laptop. Terraform and the pipeline do.
- Rotating or revoking someone's access is removing them from the group. There is no shared password or file to chase.
- Emulator connection strings (SQL Server, Redis, Service Bus emulator, Azurite) are still injected by the .NET Aspire AppHost ([dotnet-aspire.md](../architecture/dotnet-aspire.md)) and are not secrets.

**Automated tests do not touch Azure.** Unit tests and `Colorly.Api.IntegrationTests` (Testcontainers, run in CI on agents with no developer identity) use test doubles for Key Vault-backed settings, SignalR, and the auth scheme. Those fakes exist in test projects only, never in the running application.

## Renewing secrets

| Secret | Used by | Expires | How to renew |
|---|---|---|---|
| Web app's Entra client secret | Web sign-in in dev | 2027-06-22 | Add a new one to `colorly-web-dev`, put it in Key Vault (`entra-web-client-secret`), restart the web app, then delete the old one |
| Graph client secret | Role changes and account deletion in the API | 2027-06-22 | `scripts/setup-graph.sh` adds a new one to `colorly-api-graph-dev`; put it in Key Vault, restart the API, then delete the old one |

The Graph application holds `User.ReadWrite.All` (delete an account), `AppRoleAssignment.ReadWrite.All` (give and take the Admin role) and `Application.Read.All` (list who has it). Checked 2026-12-23: Microsoft offers nothing narrower for these calls, so guard its secret as the most sensitive one.

## Summary: where each secret lives

| Secret | Dev / Prod (Azure) | Local (a laptop running `Development`) |
|---|---|---|
| SQL connection string | Not a secret — Managed Identity, no password (see [terraform-strategy.md](terraform-strategy.md#least-privilege-database-access-managed-identity-not-the-aad-admin)) | Aspire-injected (local container, no password) |
| Redis connection string | Key Vault (`ConnectionStrings--Redis`) | Aspire-injected (local container) |
| Service Bus connection string | Key Vault (`ConnectionStrings--ServiceBus`) | Aspire-injected (emulator) |
| Entra External ID client secret (web app; the API needs none to validate tokens) | Key Vault (`Authentication--ClientSecret`) | User Secrets, or the dev vault if opted in (dev tenant only) |
| Any third-party API key | Key Vault | User Secrets, or the dev vault if opted in |
| Azure AI Document Intelligence (Existences OCR) | Not a secret — Managed Identity (Cognitive Services User role), endpoint in app settings | Not a secret — your `az login` identity; endpoint in User Secrets |
| Feature flags (not a secret) | Azure App Configuration | `appsettings.json` |

Same rule underneath both columns: no secret value is ever committed to source control.
