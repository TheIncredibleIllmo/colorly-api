# Hosting and Domain: Everything on Azure, Domain at GoDaddy

Decision: **host the whole application on Azure**, the .NET API *and* the Next.js frontend, with the **GoDaddy** domain pointing at it. Vercel was considered for the frontend (twice: it was the original plan, and was briefly re-adopted for speed) and **dropped**; it remains only as a portable fallback. Facts about Azure and Next.js hosting below are dated **2026-10-09**; items marked *(verify)* weren't confirmed on a running setup.

## Why all-Azure

- **One platform, one operational model.** Terraform, Azure Pipelines, Key Vault, Managed Identity, Application Insights and the custom domain are managed in one place. Vercel would add a second vendor, a second set of secrets and environment variables, and cross-cloud CORS and latency between the frontend and the API.
- **Secrets stay in Key Vault.** The web app's server-only variables (`ENTRA_CLIENT_SECRET`, `NEXTAUTH_SECRET`) come from Key Vault through App Service Key Vault references, set by Terraform, so they never pass through the pipeline or a third-party dashboard.
- **Predictable cost at MVP scale.** An App Service plan can host both apps. Vercel's free tier is for non-commercial use, and paid plans scale per seat and usage *(verify current terms)*.
- **Session behavior is simpler.** One always-on instance means the in-memory refresh-token de-duplication in [colorly-web/docs/token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md) is a real guarantee instead of the "same warm instance only" caveat it had on a serverless platform.
- **Same deployment mechanics as the API.** `AzureWebApp@1`, the same approval gates, the same Terraform patterns.

What it costs, and what replaces it:

| Lost with Vercel | Replacement on Azure |
|---|---|
| Per-PR preview deployments | Dropped for the MVP. The PR gate is lint, typecheck, unit tests and a production build, and the shared `dev` environment is the preview. Later: Container Apps revisions, App Service deployment slots (Standard tier and above) or Static Web Apps preview environments *(verify)* |
| Zero-config deploys and instant rollbacks | Azure Pipelines deploy to App Service; roll back by redeploying the previous zip (keep the last few). Slots add swap-back |
| Edge/ISR cache, edge image optimization | Single instance for the MVP, so the on-disk Next.js cache is consistent. Scaling out later needs a shared cache handler or a CDN in front (Front Door) *(verify)* |
| Vercel Analytics / Speed Insights | Application Insights (browser SDK or OpenTelemetry) |
| Env-var scoping per environment in the Vercel UI | App Service app settings per environment (Key Vault references for secrets), set by Terraform |

## Frontend hosting options on Azure (and the pick)

| Option | Verdict |
|---|---|
| **Azure App Service (Linux, Node), `output: 'standalone'`, zip deploy** ✅ | **The pick.** Same service, same `AzureWebApp@1` task and same Terraform patterns as the API, no container registry, free managed TLS certificates, can share the API's App Service plan |
| Azure Container Apps (Docker image) | A reasonable alternative and a common recommendation for new production Next.js on Azure. Needs a container registry and an image pipeline. Meilisearch already runs on Container Apps, so a managed environment exists. Choose it if you want scale-to-zero, revisions, or plan to scale out soon |
| Azure Static Web Apps (hybrid Next.js) | Works (its hybrid mode runs the server side on a managed App Service) but adds a platform with its own Next.js feature matrix and limits *(verify support for Next.js 16)*. Not worth the extra moving part |
| AKS | Over-engineered for this project |

Deployment shape: `next.config` sets `output: 'standalone'`; the pipeline builds, assembles `public/` and `.next/static` next to the standalone server, zips it, and deploys with `AzureWebApp@1`; the startup command is `node server.js`. See [colorly-web/docs/nextjs-framework.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/nextjs-framework.md).

## Topology

```
GoDaddy DNS ──► www.<domain>      ─CNAME─► colorly-web-prod.azurewebsites.net   (Next.js, App Service)
              api.<domain>        ─CNAME─► colorly-api-prod.azurewebsites.net   (.NET API, App Service)
              dev.<domain>        ─CNAME─► colorly-web-dev.azurewebsites.net
              api-dev.<domain>    ─CNAME─► colorly-api-dev.azurewebsites.net
              login.<domain>      ─CNAME─► Azure Front Door ─► <tenant>.ciamlogin.com   (Phase 2, optional: Entra custom URL domain)
              <domain> (apex)     ─────────► redirect to https://www.<domain>
```

| Hostname | Environment | Serves |
|---|---|---|
| `www.<domain>` | Production | Web app |
| `api.<domain>` | Production | API |
| `dev.<domain>` | Development | Web app |
| `api-dev.<domain>` | Development | API |
| `login.<domain>` / `login-dev.<domain>` (Phase 2) | Prod / dev tenant | Entra sign-in page, branded ([../auth/authentication-strategy.md](../auth/authentication-strategy.md)) |

`<domain>` is your GoDaddy domain. Keep canonical URLs on `www.<domain>` (a plain CNAME is clean at GoDaddy; apex CNAMEs are not allowed in DNS). `www.<domain>` and `api.<domain>` share a registrable domain, so they are same-site: cookies and CORS are simpler than a cross-vendor setup.

## Steps: connect a GoDaddy domain to an Azure App Service

Repeat for each hostname. The first time, do `api-dev` and `dev` to learn the flow, then production.

1. **Create the app** (Terraform `app-service` / `web-app` modules). Note its default host name (for example `colorly-web-dev.azurewebsites.net`) and, in the portal under **Custom domains**, the **Custom Domain Verification ID** Azure uses to prove you own the domain.
2. **In GoDaddy** (My Products → DNS → Manage DNS), add two records per hostname:
   - `CNAME`: host `dev` → value `colorly-web-dev.azurewebsites.net`
   - `TXT`: host `asuid.dev` → value `<Custom Domain Verification ID>`
   Leave any existing `MX` records alone if the domain is used for email.
3. **In Azure**: App Service → **Custom domains → Add custom domain** → "All other domain services", enter `dev.<domain>`, validate, add.
4. **TLS**: App Service → **Certificates → Add a free managed certificate** for that hostname, then bind it (SNI SSL). Managed certificates are free and renew automatically *(verify any limits for your tier)*.
5. **Hardening**: turn on **HTTPS Only** and minimum TLS 1.2 (in Terraform).
6. **Apex redirect**: make `https://<domain>` redirect to `https://www.<domain>`. Options: GoDaddy's domain forwarding (simplest, but verify it serves HTTPS for the apex), or an A record to the web app's inbound IP plus an app-level redirect (`redirects` in `next.config`). Pick one in the setup spike.
7. **Verify** with `dig`/`nslookup` (CNAME and TXT visible), then `curl -I https://dev.<domain>`.

Terraform side: custom hostname bindings and managed certificates use `azurerm_app_service_custom_hostname_binding`, `azurerm_app_service_managed_certificate` and `azurerm_app_service_certificate_binding` *(verify these work with Linux web apps in your provider version)*. On 2026-12-21 we chose to manage DNS as code via **Azure DNS** (`infra/terraform/modules/dns-zone`, keeping the domain registration at GoDaddy and pointing its four nameservers at Azure DNS), which lets Terraform create the CNAME/TXT records, hostnames, and managed certificates together without manual DNS edits per hostname.

`dev` has been behind Cloudflare's free plan since 2026-12-24: DNS records are managed in Cloudflare, and the apps accept only its addresses. How, and how to undo it: [infra/terraform/README.md](../../infra/terraform/README.md#cloudflare).

## Configuration that depends on the hostnames

| Setting | Value |
|---|---|
| `NEXTAUTH_URL` (web) | `https://www.<domain>` (prod), `https://dev.<domain>` (dev) |
| `NEXT_PUBLIC_API_URL` (web, **build-time**) | `https://api.<domain>` (prod), `https://api-dev.<domain>` (dev) |
| API CORS origins | `https://www.<domain>`, `https://dev.<domain>`, `http://localhost:3000`; no wildcard ([../architecture/rate-limiting-and-cors.md](../architecture/rate-limiting-and-cors.md)) |
| Entra redirect URIs | `https://www.<domain>/api/auth/callback/...` on the prod app registration; `https://dev.<domain>/...` and `http://localhost:3000/...` on the dev one |
| Sitemap / canonical URLs | `https://www.<domain>` ([colorly-web/docs/seo-metadata-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/seo-metadata-strategy.md)) |
| CSP `connect-src` | The API origin plus the Application Insights ingestion endpoint |

**`NEXT_PUBLIC_*` values are inlined at build time**, so the dev and prod web builds are separate builds of the same commit (each with its own API URL and the same version string), not one artifact promoted. Accept that, or switch to a runtime-config pattern (the root layout reads a server-only `API_URL` and passes it to the client) if you want to build once. The web pipeline in [ci-cd-strategy.md](ci-cd-strategy.md) builds per environment.

## Cost levers (check current Azure pricing before deciding)

- One Linux **App Service plan per environment hosting both the API and web apps** is the cheapest start; split them when one starves the other.
- Basic tier has no deployment slots or autoscale; Standard and above add them.
- Free managed certificates mean no certificate spend; **Front Door has a monthly base fee**, which is why it is deferred to Phase 2 and used only for the Entra custom domain.
- Keep dev on Basic or Free SKUs ([../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)).

## If you ever go back to Vercel

Next.js is portable. The change would be: the web CD pipeline's deploy steps (Vercel CLI instead of `AzureWebApp@1`), removing the `web-app` Terraform module, DNS for `www`/`dev` (to Vercel's values), the CORS preview pattern for PR previews on the dev API, and moving the web secrets into Vercel's project settings. The API and its pipeline are unaffected. Keep Vercel's production branch pointed at a never-pushed branch and deploy production only from the approved pipeline stage, so the Admin approval requirement still holds.

## Open items to verify in the setup spike

1. GoDaddy apex redirect over HTTPS (forwarding vs. A record plus app redirect).
2. Whether the free managed certificate and custom hostname bindings work on the chosen plan tier with Terraform and Linux apps.
3. The Next.js `standalone` deployment on App Service: startup command, `public/` and `.next/static` copy, Node version, and image/cache behavior on one instance.
4. Whether the web app needs a CDN (Front Door) for static assets once traffic grows.
5. Phase 2: share one Front Door profile between `login.<domain>` and (optionally) the web and API hostnames, and its cost.
