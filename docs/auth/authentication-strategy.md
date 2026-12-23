# Authentication & Authorization Strategy

Resolves pendings #11 ("Auth and AuthZ... I need suggestions"). Duende IdentityServer and Microsoft Entra ID for Business/B2B were ruled out as paid; the requirement was for something easy to run with OIDC.

## Decision: Microsoft Entra External ID

Chosen over the two alternatives considered (Keycloak self-hosted, Auth0):

| Option | Cost | Ops burden | Why chosen / not chosen |
|---|---|---|---|
| **Microsoft Entra External ID** ✅ | Free up to 50,000 monthly active users | None — fully managed SaaS, no container to run | The rest of the stack is already Azure (App Service, Azure SQL, Service Bus, Functions, SignalR — see [../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)). Adding Entra External ID means zero new infrastructure to provision, patch, or monitor, and it's the direct successor to the "Azure AD B2C" option the original doc already had listed. At MVP scale (hundreds of hobbyist users), the free tier isn't a constraint for years. |
| Keycloak (self-hosted) | Free, no user cap, ever | High — a container to run, patch, and back up (e.g. on Azure Container Apps) | Most control and zero lock-in, but it's a whole extra service to operate for a small team shipping an 8-10 week MVP. Revisit if the project ever needs to leave Azure entirely. |
| Auth0 | Free up to 7,500 MAU, then steep | Low — managed SaaS | Smoothest DX of the three, but it's a third-party vendor sitting outside the otherwise all-Azure stack, and the free tier is smaller than Entra External ID's. |

## Integration

- **Backend**: `Microsoft.Identity.Web` validates the JWT bearer token issued by Entra External ID on every API request. `RequireAuthorization()` on Minimal API endpoint groups (an `IAdminEndpoint` slice gets the Admin policy), and every policy also requires the `access_as_user` scope, so a service's own token is not a user; the handler itself (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)) can additionally enforce resource-level authorization (e.g. "only the recipe's owner can edit it") inside the command handler, since that check needs the loaded entity, not just the token claims.
- **Frontend**: standard OIDC Authorization Code + PKCE flow from Next.js, via `next-auth` configured with Entra External ID as the OIDC provider. Access token attached to API calls via the existing Axios interceptor pattern from the original doc.
- **Social login**: phased, see "Sign-in methods by phase" below. Google and Apple are built-in identity providers for external tenants, configured on the tenant with no app code. **GitHub is dropped**: an earlier draft claimed it was supported as a tenant-level provider, but it isn't among the built-in providers (Google, Apple, Facebook) and GitHub isn't a standard OIDC provider, so adding it would need a custom OIDC federation with no clear payoff for a paint-recipe app.

## Signing in from browser tests (Playwright)

A browser test cannot use the Microsoft-hosted sign-in page (it asks for a real account, a code by email, and Microsoft may block automated sign-in). So the API has a second way in that exists only on a developer's machine:

- Set `E2E:SigningKey` (environment variable `E2E__SigningKey`, or User Secrets; at least 32 characters; never committed). The same key is given to the web app.
- On Azure the key stops the API from starting, whatever the environment name: whoever holds it can sign in as anyone.
- With the key set **and the environment Development**, the API accepts tokens signed with that key (HS256, issuer `colorly-e2e`) instead of Entra tokens. A token needs the claims a real one has: `oid` (the user), `scp` = `access_as_user`, and `roles` = `Admin` for an Admin. Everything after the token (user row creation, the Admin policy, blocked users) runs for real.
- In any other environment the key is ignored, and a key shorter than 32 characters stops the API from starting. The test project has tests for both.
- While the key is set the API does not accept Entra tokens, so unset it to sign in with a real account.

The web side of this (how the app mints the token and the session) is in [colorly-web e2e](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/e2e-testing.md), and the tests that use it are in the [colorly-e2e](https://github.com/TheIncredibleIllmo/colorly-e2e/blob/main/docs/running-the-tests.md) repo.

## Sign-in methods by phase

| Phase | Methods | Notes |
|---|---|---|
| MVP | Email + password, or email one-time passcode, whichever the user flow enables | No third-party developer accounts to create or maintain |
| **Phase 2** | **Google**, **Apple** (added to the same user flow) | Pure tenant configuration; the API, `next-auth` setup and `Users` shadow table do not change. The token's `oid` is still the stable user key |

Things to know before Phase 2 starts:

- **Account linking is not automatic.** A user who registered with email and password and later taps "Continue with Google" using the same email address ends up with a *different* Entra account and a different `oid`, so they appear as a new user with none of their recipes. Decide the policy before launch, and confirm in the Entra docs and in a test tenant how External ID treats a matching email across providers. Do not assume it merges.
- **Apple may hide the email.** With Sign in with Apple, users can choose "Hide my email", which gives the app a relay address. Nothing in this app depends on a real email (identity fields stay in Entra), but any future email feature must tolerate relay addresses.
- **Apple needs a paid Apple Developer Program membership**, and its client secret (generated from the downloaded `.p8` key) **expires every 6 months** and must be renewed manually in the Entra admin center. Put a recurring reminder in the team calendar, and add the renewal date to the runbook.
- **Google may require app verification** (for example after changing the OAuth consent-screen logo). Start the verification early, since sign-in can show an "unverified app" warning until it completes.

### Phase 2 steps: Google

1. In the [Google Cloud console](https://console.cloud.google.com/), create a project and configure the **OAuth consent screen** (User type **External**). Under **Authorized domains** add `ciamlogin.com` and `microsoftonline.com`, plus your custom domain if you set one up (next section).
2. Create credentials → **OAuth client ID** → **Web application**. Add the redirect URIs from the Microsoft doc for your tenant (they contain the tenant ID and tenant subdomain, on both `login.microsoftonline.com` and `ciamlogin.com`; the current list is in [Add Google as an identity provider](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-google-federation-customers)). If you use a custom URL domain, also add the matching `https://<custom-domain>/<tenant-ID>/federation/...` URIs.
3. Copy the **Client ID** and **Client secret**.
4. In the Entra admin center (external tenant): **Entra ID → External Identities → All identity providers → Built-in → Google → Configure**. Paste the client ID and secret, then **Save**.
5. Add Google to the sign-up/sign-in **user flow** (see [Add an identity provider to a user flow](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-add-identity-provider-to-user-flow-customers)).
6. Test with a throwaway Google account, then with an account whose email already exists locally (see account linking above).

### Phase 2 steps: Apple

1. In the Apple Developer portal, under **Certificates, IDs & Profiles**, register an **App ID** with the **Sign in with Apple** capability. Note the **Team ID**.
2. Register a **Services ID** (its identifier is the Entra "client ID"). Configure **Sign in with Apple** on it: select the primary App ID, add the domains (`<tenant-name>.ciamlogin.com`, `<tenant-id>.ciamlogin.com`, all lower-case), and add the return URLs (`https://<tenant-id>.ciamlogin.com/<tenant-id>/federation/oauth2` and the variants in the [Microsoft Apple guide](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-apple-federation-customers)).
3. Under **Keys**, create a key with **Sign in with Apple** enabled, note the **Key ID**, and download the `.p8` file once (it can't be downloaded again). Store it in Key Vault, not in the repo ([../infrastructure/secrets-management.md](../infrastructure/secrets-management.md)).
4. In the Entra admin center: **All identity providers → Built-in → Apple**. Enter the Services ID, Team ID, Key ID and the `.p8` contents, then **Save**.
5. Add Apple to the user flow and test. Then calendar the 6-month secret renewal.

## Making the sign-in page look like this app (not Microsoft)

**Yes, it can be customized, within limits.** The external tenant's sign-in, sign-up and password-reset pages are Microsoft-hosted ("browser-delegated" authentication). You can restyle them substantially, but you can't replace the page with your own HTML:

| Can customize | Cannot (for web) |
|---|---|
| Background image or color, favicon, banner logo, square logo (light and dark), page layout (full or partial background), show/hide header and footer, footer links (your privacy policy and terms), sign-in page text, labels and custom text, password-reset link text, **custom CSS**, tenant name (replaces the Microsoft banner), and a custom domain in place of `ciamlogin.com` | Custom HTML templates for the pages, or moving the form fields into your own React components. **Native authentication** (you own the UI) exists for iOS/Android; at the time of writing it isn't available for web apps, and Microsoft lists web/SPA support only as a goal |

The neutral default branding of an external tenant doesn't carry Microsoft branding, and if your custom branding fails to load, it falls back to that neutral look.

### Steps

Do these in the **external** tenant (switch tenants with the Settings icon in the Entra admin center). You need at least the **Organizational Branding Administrator** role.

1. **Prepare assets** from the app's design tokens ([colorly-web/docs/ui-styling-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/ui-styling-strategy.md) and [colorly-web/docs/mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md)): a background image or brand color, a favicon, a banner logo, and square logos for the light and dark themes. PNG is preferred (JPG accepted). Check each image's size limits in the portal's upload hints and in the [branding guide](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-customize-branding-customers).
2. **Set the tenant name** to the app's name: **Tenant properties → Name**. This replaces the Microsoft banner in the neutral default sign-in page and appears in verification emails.
3. **Open Company branding**: **Entra ID → Custom Branding → Default sign-in → Edit**. Then go through the tabs:
   - **Basics**: favicon, background image, fallback background color.
   - **Layout**: template (full or partial background), show/hide header and footer, and **upload custom CSS**.
   - **Header**: logo.
   - **Footer**: point *Privacy & Cookies* and *Terms of Use* at this app's own pages, or Microsoft's links stay.
   - **Sign-in form**: banner logo, square logos (light and dark), sign-in page text (Markdown-style links, bold and italics; 1,024 characters max, no sensitive information), self-service password-reset link text.
   - **Text**: custom text and attribute labels. The same strings can also be edited per user flow, and both write to the same JSON, so the last edit made in either place wins. Pick one place to own them and record it here.
4. **Write the custom CSS.** Start from the [CSS template reference](https://learn.microsoft.com/en-us/entra/fundamentals/reference-company-branding-css-template) for the supported selectors, rather than guessing class names. Mirror the app theme: the same font family (Geist), primary color and button radius as the app's theme (see [ui-styling-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/ui-styling-strategy.md#theme-the-design-tokens)), and add an `@media (prefers-color-scheme: dark)` block so the page follows the same light/dark behavior as the app. External ID tenants keep custom-CSS support, per the information available when this was written; confirm that still holds when you do this step.
5. **Translate**: the app ships English and Spanish ([colorly-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/i18n/localization-strategy.md)). Add the Spanish language to the user flow and supply the translated custom text, otherwise the hosted page will be English-only for Spanish users.
6. **Test** by running the user flow from the portal (**User flows → Run user flow**) and on a phone-width viewport, in light and dark mode, then through the real app. Branding changes can take a few minutes to appear.
7. **Optional but recommended before Phase 2: a custom URL domain** (`login.<domain>` instead of `<tenant>.ciamlogin.com`, using the GoDaddy domain; see [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md) for the hostname plan, with `login-dev.<domain>` for the dev tenant). It requires adding and verifying the domain in the external tenant, creating an **Azure Front Door** (Standard or Premium) pointing at `<tenant>.ciamlogin.com`, a CNAME and TXT validation in DNS, and enabling the Front Door route. Then update `next-auth`'s issuer to the custom domain and consider asking Microsoft support to block the default domain. Do this *before* registering the Google and Apple redirect URIs so they are registered once. This adds a billable Azure resource (check Front Door pricing) and a DNS record to maintain, so it's a judgment call for a hobby-scale launch; the branding steps above work fine on the default domain.

### Make the experience feel native: own the entry point

The hosted page is a hop, not the whole login experience. Keep everything the user sees *before* it under this app's control:

- Build the app's own `/login` page (themed, localized) with a single **Continue** button that calls `signIn("microsoft-entra-id")` (the `next-auth` Entra provider). In Phase 2 the hosted page is where Google and Apple appear alongside email.
- Keep the redirect short and predictable: send the user straight to the hosted page, and return them to the page they came from (`callbackUrl`).
- Consider whether the Phase 2 Google/Apple buttons should live on the app's page and skip the account chooser. That would need a way to pre-select the identity provider; External ID's support for this was not verified here, so treat it as a spike item rather than a requirement.

## Environments

Two Entra External ID tenants, one per environment ([../devops/environments.md](../devops/environments.md)): a **dev** tenant, used by laptops and the deployed dev API/web, and a **prod** tenant. They have separate app registrations, user flows, branding, Graph permissions and (Phase 2) separate Google/Apple registrations. Local development signs in against the real dev tenant (localhost redirect URIs are registered on the dev app registrations only, never on prod). The earlier idea of a fake JWT scheme for running the app locally is dropped: it exists only in automated tests (`WebApplicationFactory`, CI), registered by the test host, never by the application itself.

### The dev tenant as built

Created 2026-12-17. The repo is public, so tenant and client ids are not written in it. Find them in the Entra admin center (switch to `colorly-dev` → **App registrations**).

| Item | Value |
|---|---|
| Tenant | `colorly-dev`, `colorlydev.onmicrosoft.com`, country Mexico |
| Azure resource | `colorlydev.onmicrosoft.com` in resource group `colorly-identity-dev` (subscription `colorly`), billed per monthly active user |
| Issuer | `https://<tenant-id>.ciamlogin.com/<tenant-id>/v2.0` |
| API registration | `colorly-api-dev`, ID URI `api://colorly-api`, scope `access_as_user`, app roles `Admin` and `Painter`, `email` optional claim, v2 tokens |
| Web registration | `colorly-web-dev`, redirect `http://localhost:3000/api/auth/callback/microsoft-entra-id`. No client secret yet |
| API docs registration | `colorly-api-docs-dev`, public (PKCE) client, redirect `http://localhost:15180/scalar/` |
| User flow | `colorly-signup-signin`: email and password, collects Display Name, linked to the web and API docs registrations. **Self-service sign-up is off in dev since 2026-12-23** (`isSignUpAllowed: false`): only accounts an Admin creates in the tenant can sign in. [Microsoft's page](https://learn.microsoft.com/entra/external-id/customers/how-to-disable-sign-up-user-flow) shows the one Graph call that turns it on again |
| Token lifetime | Policy `colorly-api-15-minute-access`, assigned to the API |

The API reads these settings from .NET User Secrets (VS Code: right-click `Colorly.Api` → **Manage User Secrets**). Without them the API still runs and serves the catalog, but accepts no token.

```bash
cd Colorly.Api
dotnet user-secrets set "Entra:Instance" "https://colorlydev.ciamlogin.com/"
dotnet user-secrets set "Entra:TenantId" "<tenant id>"
dotnet user-secrets set "Entra:ClientId" "<colorly-api-dev client id>"
dotnet user-secrets set "Entra:Scope" "api://colorly-api/access_as_user"
dotnet user-secrets set "Entra:DocsClientId" "<colorly-api-docs-dev client id>"
dotnet user-secrets set "Entra:DocsRedirectUri" "http://localhost:15180/scalar/"
```

To sign in while there is no web app, run the AppHost, open Scalar and use **Authorize**. To make a signed-up user an Admin: `./scripts/grant-admin.sh <email>`.

Not done yet: company branding, the Spanish language on the user flow, a Microsoft Graph registration (account deletion and role changes), and the prod tenant.

## AuthZ model

- **Roles** as Entra External ID app roles. Only `Admin` changes anything: an assigned user's token carries `roles: ["Admin"]`. Someone who signs up by themselves gets no role claim at all, and that means `Painter`. A `Painter` app role is defined too, but nothing requires it.
- **Ownership-based checks** (view/edit/delete/convert your own recipe, manage your own favorite paints and Existences) live in command handlers and the owner-scoped stored procedures, not in the token — the token proves *who* the user is, the handler decides *what* they can do to a specific entity, using the `Users` shadow table's `Id` (Entra `oid` claim) as the FK (see [../database/schema.md](../database/schema.md)).
- Paint browsing, paint detail and camera color-match stay unauthenticated — no token required for the read-only catalog. Everything about recipes and favorites requires a token: recipes are private to their owner (see [schema.md](../database/schema.md#recipe-visibility-owner-only)).

## Role capabilities

| Ability | Painter | Admin |
|---|:---:|:---:|
| Browse/search paints, camera color-match | ✅ | ✅ |
| Create/edit/delete/convert own recipes | ✅ | ✅ |
| Favorite paints | ✅ | ✅ |
| Keep Existences (owned paints): scan, add, remove — see [existences.md](../architecture/existences.md) | ✅ | ✅ |
| Request deletion of own account (GDPR erasure — see below) | ✅ | ✅ |
| Read any user's recipe by id (support) | – | ✅ |
| Create/edit paints in the catalog (`POST`/`PUT /api/paints`) | – | ✅ |
| Bulk-import the paint catalog (see [../workflows/database-seeding.md](../workflows/database-seeding.md)) | – | ✅ |
| Add and edit brands, upload brand logos | – | ✅ |
| Assign roles / manage user accounts (suspend, restore) | – | ✅ |
| View audit trail (`CreatedBy`/`UpdatedBy`/`IsDeleted`) on any record | – | ✅ |

In the web app an Admin reaches all of these from the **Admin** link in the top bar (a shield button in the phone header, and an item in the avatar menu), shown only when the token carries the `Admin` role (see [colorly-web/docs/mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#app-shell--navigation)). `Admin` has every `Painter` ability plus everything above — enforced by the `Admin` authorization policy, which `IAdminEndpoint` slices get automatically (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)). There is no `Moderator` role: with comments and every other community feature removed (pendings #49) there is no user-generated content for anyone else to moderate.

### What this app owns about a user vs. what Entra owns

Prompted by a direct question: is `Users.PreferredBrand` worth having, and if not, is there a more valuable field to store instead (email, first name, last name)? Answer: **drop `PreferredBrand`; keep `Email` as a read-only copy of the Entra value, refreshed at sign-in (revised, see below); don't add first/last name.** The fix for "there's no way to update your email/name/password" is a link out, not a local edit form.

**`PreferredBrand` is removed.** It modeled a sticky "default brand filter," but nothing in this app actually reads it — the paint search filter and the create-recipe ingredient picker (see [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md)) already let a user pick a brand in the moment, which covers the real need without a persisted preference nobody asked for. `Brands` (see [schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column)) is still fully justified without it — the ingredient-brand dropdown and the recipe-conversion target-brand selector are reason enough on their own.

**`Email` stays as a column — a copy, not a second source of truth (revised decision).** An earlier version of this section dropped email from the `Users` table on the grounds that a local copy goes stale when the user changes it in Entra. The column has real value, though: the Admin user search (`GET /api/v1/admin/users?q=` matches username *or* email), support ("which account is this?") and GDPR erasure all need the email next to the app's own data, and a Microsoft Graph call per lookup would be slower and need more permissions. The staleness problem is solved the easy way rather than with a sync job:

- **Entra stays the system of record.** The email is never edited in this app; changes happen on Entra's hosted page via "Manage account" (below).
- **The copy is refreshed on every sign-in** from the access token's `email` claim, by the same step that creates the `Users` row the first time (see "First sign-in: creating the `Users` row" below). At worst it's stale until the user's next sign-in, which is acceptable for an admin search and support field.
- **It's nullable.** If a token arrives without an `email` claim, the row is still created and `Email` stays `NULL` rather than failing sign-in. With Apple's "Hide my email" (Phase 2) it holds the relay address, which is fine for every use above.
- **It is PII**: never logged (see the PII rule in [backend-architecture.md](../architecture/backend-architecture.md#pipeline-validation-retries-and-tracing-the-one-cross-cutting-layer)), shown only to its owner and to Admins (`UserDto` is Admin-only), and overwritten by GDPR erasure.

First and last name remain Entra-only: nothing in the app needs them. The `Users` table holds the fields the app needs next to its own data (see the note in [schema.md](../database/schema.md): `Username`, `Email`, `PreferredLocale`, `AvatarPath`).

**The actual gap the question surfaced is real, though**: there was no way for a user to update their email/name/password *at all*, in-app or otherwise — same for login, which redirects out to Entra and never comes back with an edit affordance. The fix is a **"Manage account" link** in Account Settings (see [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md) screen 7) that redirects to Entra External ID's own hosted self-service experience — the same OIDC-adjacent mechanism `next-auth`'s Entra provider already uses for sign-in, not a new endpoint this app's API serves. Concretely, this is a `window.location` redirect built from tenant configuration already present for auth (the tenant's user-flow/policy URL), landing the user on Entra's own "edit profile" or "change password" page and returning them to the app afterward — zero new backend surface, since the app was never going to be the system of record for that data anyway.

| Field | Owned by | Editable how |
|---|---|---|
| `Username` | This app | Set at first sign-in from the token's `name` claim (see below); a rename flow is a small future addition, not part of this pass |
| `Email` | **Entra External ID** (system of record); this app keeps a read-only copy | Via the "Manage account" redirect; the copy in `Users.Email` refreshes at the next sign-in |
| `AvatarPath` | This app | In-app — `POST /api/users/me/avatar`, see [user-avatar-storage.md](../architecture/user-avatar-storage.md) |
| `PreferredLocale` | This app | In-app — a display preference, not identity |
| Name, password | Entra External ID | Via the "Manage account" redirect — never this app's API, never stored here |
| ~~`PreferredBrand`~~ | Removed | N/A — wasn't read anywhere, no replacement needed |

### First sign-in: creating the `Users` row

Every table that references a user (`PaintRecipes`, `UserFavorites`, `UserPaintInventory`) has a foreign key to `Users.Id`, so the row must exist before the user's first write. The easiest reliable approach is **just-in-time provisioning in the API**, with no Entra-side extension and no separate "complete your profile" step:

1. A small ASP.NET Core middleware, `UserProvisioningMiddleware` in `Common/Identity/`, runs after authentication on every request that carries a signed-in user's token.
2. It calls `sp_UpsertUser` with `oid`, the `email` claim (or `NULL`) and the `name` claim. The procedure inserts the row if it's new and otherwise only refreshes `Email`; it never changes `Username`, `IsDeleted` or anything else the app owns. See [schema.md](../database/schema.md#first-sign-in-sp_upsertuser).
3. The procedure returns `IsBlocked`. For a suspended or erased user the middleware answers `403` and no endpoint runs, including public ones called with that token. The result is not cached, so suspension takes effect on the user's next request.

So the row appears on the user's first API call, and `Email` follows Entra on the next request after the token carries the new value. Why this over the alternatives:

| Option | Verdict |
|---|---|
| **API middleware + `sp_UpsertUser`** ✅ | Chosen: one middleware and one procedure, works for every client, self-healing if a row is ever missing |
| A `next-auth` `signIn` callback calling a "sync me" endpoint | Depends on the web app; a failed call leaves a user with no row and every write fails on the foreign key |
| An Entra External ID custom authentication extension calling the API during sign-up | Needs a publicly reachable endpoint, its own authentication and a timeout story; more moving parts for the same result |

**The `email` claim in the access token** (checked in the dev tenant): the API sees the **access token** issued for `api://colorly-api`, not the ID token. `email` is added as an optional claim on the API app registration, and it arrives filled from the account's `mail` attribute; an account without one gets no claim. `name` arrives from the Display Name that the user flow collects; if it is ever missing, the procedure falls back to `painter-{first 8 characters of oid}`. Keep the API app registration single-tenant: optional claims aren't emitted for multi-tenant registrations.

### Reconciling "Admin creates Users" with Entra External ID

Identity is fully delegated to Entra External ID — end users self-register via the OIDC flow above, so the app never collects or stores a password. "Admin creates/manages Users" therefore means two narrower things, not raw account creation:
1. **Role assignment** — promoting an existing (already self-registered) user to `Admin`, via `PATCH /api/admin/users/{id}/role`, which calls the Microsoft Graph API on the admin's behalf to set the Entra App Role. Built: `PATCH /api/v1/admin/users/{id}/role` (`Features/Admin/AssignRole.cs`) assigns or removes the Admin app role through Microsoft Graph, and `GET /api/v1/admin/users` shows each user's role. Graph needs an app registration with the application permissions `AppRoleAssignment.ReadWrite.All`, `User.ReadWrite.All` and `Application.Read.All` (admin consent; the last one is read-only and is what lets the API list who holds the Admin role: without it Graph answered 403 and the user list showed no roles), and these settings, kept in user secrets (never in git): `Graph:TenantId`, `Graph:ClientId`, `Graph:ClientSecret`, `Graph:ApiServicePrincipalId` (the object id of the API's enterprise application) and `Graph:AdminAppRoleId` (the id of its Admin role). `./scripts/setup-graph.sh` does all of this for the dev tenant (run it once, signed in with `az login` as a user who may grant admin consent): it creates the `colorly-api-graph-dev` registration, grants the three permissions, adds a 6-month client secret and writes the five settings to user secrets without printing the secret. Without them a role change answers 503, the user list shows no roles (`role` is null) and `./scripts/grant-admin.sh` still works in dev. The change reaches the user's token when it is renewed. An Admin cannot take the role from themselves or suspend themselves. Not tested against a real tenant yet.
2. **Inviting a staff member who has no account yet** — Entra External ID's B2B invite flow (an email invite the recipient completes via self-registration), not a form that collects a password server-side. A "create user with password" endpoint would directly contradict the zero-local-credentials decision above.

### GDPR erasure: anonymize, don't just suspend

Admin-initiated suspend (`IsDeleted = 1`, see the capability table above) is account *suspension* — the row, including `Email`/`Username`, stays intact. That's the wrong mechanism for a user-initiated "delete my account" request: suspension is reversible and keeps PII around; erasure has to actually remove it. Erasure keeps the `Users` row (so audit columns elsewhere, such as `Paints.CreatedBy` for an Admin, still resolve) but **anonymizes PII in place**, and removes the user's own data in the same transaction:

```csharp
// Features/Users/EraseOwnAccount.cs
public static class EraseOwnAccountHandler
{
    public static async Task<Result> Handle(EraseOwnAccountCommand command, IDbConnection db, CancellationToken ct)
    {
        // sp_EraseUser, one transaction: sets Email/Username to a generated placeholder
        // ('erased-{Id}@deleted.local', 'Deleted User') and IsDeleted = 1, clears AvatarPath,
        // and deletes their recipes, projects, favorites, Existences and shopping list for good. All of it was
        // private, so nothing other users rely on is lost.
        // The avatar blobs are deleted separately (Blob Storage isn't in the transaction).
        await db.ExecuteAsync(new CommandDefinition(
            "sp_EraseUser", new { UserId = command.UserId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result.Success();
    }
}
```

Exposed as `DELETE /api/users/me` (self-service, any authenticated user erasing their own account) — distinct from the Admin's `DELETE /api/admin/users/{id}` (suspend, reversible, no anonymization) already in [../api/api-contract.md](../api/api-contract.md). This is deliberately the same anonymize-in-place shape for both, though: an Admin handling a GDPR request on a user's behalf (e.g. a support email instead of the user finding the self-service option) should call the same `sp_EraseUser`, not the suspend endpoint.

**Built:** `DELETE /api/v1/users/me` (`Features/Users/EraseOwnAccount.cs`) runs `sp_EraseUser`, deletes the profile photos and then deletes the Entra account through Graph. The app's data is erased first and stays erased: if the photos or Graph fail, or Graph is not configured, the request still answers 204 and the log says which account to finish by hand.

**This covers the app's own data only.** Entra External ID still holds the actual login identity (email, sign-in history) — full erasure also requires deleting the Entra account via the Microsoft Graph API (`DELETE /users/{id}`), which `EraseOwnAccountHandler` should call after the anonymization succeeds. Both steps together satisfy a GDPR Article 17 request; anonymizing the shadow table alone does not.

### Content moderation: not needed

Comments, the Community page and public recipes were removed (pendings #49), so the app has no user-generated content that other users can see: recipes are private, and favorites are a private list of catalog paints. The moderation design that used to live here (Admin comment removal, comment bans, the Azure AI Content Safety pre-screen and a deferred report queue) was deleted with them. If a public or shared feature is ever added back, moderation has to be designed again as part of that feature.

The one user-visible value left is the **profile photo**, shown only to its owner and to Admins (see [user-avatar-storage.md](../architecture/user-avatar-storage.md)).

## Antiforgery (CSRF): not needed, on purpose

Antiforgery protects a site that a browser signs in to **with a cookie**: the browser attaches the cookie to every request to that site, even one an attacker's page triggers, so the server needs a second secret (the antiforgery token) to tell the two apart.

This API does not use cookies. Every request carries `Authorization: Bearer <access token>`, which the web app adds itself in code ([colorly-web/docs/token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md)); a browser never attaches it on its own. An attacker's page has no token to send, so there is nothing to forge. Adding antiforgery would add moving parts (a token endpoint, a header on every call, a second state to expire) and block no attack.

| | Pros of adding it | Cons of adding it |
|---|---|---|
| Today (bearer token) | A second, redundant check | Extra token round trip, more code in the web app, new failure modes (expired antiforgery token), no attack closed |

What protects the API against the neighbouring attacks instead:

- **Cross-site calls from a browser:** CORS allows only the configured origins, and never sends credentials (`Cors:AllowedOrigins`).
- **Stolen or wrong token:** short-lived access tokens, the `access_as_user` scope on every policy, and the Admin policy on admin endpoints.
- **Script injection stealing the token:** the web app's Content-Security-Policy ([colorly-web/docs/nextjs-framework.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/nextjs-framework.md)), and the app never writes the token to `localStorage`. The next-auth session cookie belongs to the web app's own domain; the API never reads it, so it is not a cookie the API trusts.

The four multipart endpoints (profile photo, brand logo, catalog import, paint identify) call `.DisableAntiforgery()` for this reason: .NET asks for an antiforgery token on every form upload unless told otherwise, and with a bearer token there is no cookie to forge.

**Revisit if** the API ever accepts a cookie as proof of who the caller is (for example, if the Next.js server started forwarding its session cookie to the API, or a page under the API's own domain used cookie sign-in). Then every state-changing endpoint needs antiforgery, not only the uploads.

## Token lifetime & refresh

| Lifetime | Value | Where it is set |
|---|---|---|
| Access token | 15 minutes | A token lifetime policy on the API registration (checked: `expires_in` is 899) |
| Refresh token | Entra's default: 90 days of inactivity for the web app, 24 hours for a browser-only client such as Scalar | [Not configurable](https://learn.microsoft.com/entra/identity-platform/refresh-tokens) |
| Web session | 7 days from sign-in | `next-auth`, in the web app |

The original checklist asked for 7-day refresh tokens. Entra no longer allows setting that, so the 7-day limit belongs to the web app's session instead. How "refresh handled silently" works is below; the concrete `next-auth` implementation (the `jwt` callback, the Axios retry, SignalR reconnection) lives in [colorly-web/docs/token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md).

**The backend never participates in refreshing a token.** Refresh is entirely a conversation between `next-auth` (server-side, in the Next.js app) and Entra External ID's own token endpoint — this app's API only ever validates whatever access token it's handed on a given request via `Microsoft.Identity.Web`, and has no route, no logic, and no reason to know a refresh token exists at all. This is a direct consequence of the "identity fully delegated to Entra External ID" decision at the top of this doc — refresh-token handling would be exactly the kind of credential-adjacent logic that decision keeps out of this app's own code.

### 401 vs. 403 — two different failures, and only one of them means "refresh and retry"

Worth being explicit about, since conflating them would make a client retry-loop on requests retrying can never fix:

| Status | Where it comes from | What it means | Client reaction |
|---|---|---|---|
| **401 Unauthorized** | `Microsoft.Identity.Web`'s JWT bearer authentication middleware, **before** the request ever reaches an endpoint or handler — a missing, malformed, or **expired** access token | "I don't know who you are" (or don't anymore) | Refresh the access token, then retry the original request once — see [token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md) |
| **403 Forbidden** | A command/query handler returning `Result.Failure(Error.Unauthorized(...))`, mapped by `ToHttpResult()` (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md#error-handling-the-result-pattern)) | "I know exactly who you are, and you're not allowed to do this" (e.g. a `Painter` hitting an Admin-only route, or editing someone else's recipe) | Show the error as-is — a fresh access token changes nothing about whether the caller is an Admin |

A 401 never reaches the `Result`/`ErrorType` pattern at all — it's rejected by ASP.NET Core's authentication middleware itself, ahead of routing. This is also why `ErrorType.Unauthorized` (a domain-level authorization failure a handler decides) maps to `403`, not `401`, in the table in [backend-architecture.md](../architecture/backend-architecture.md#error-handling-the-result-pattern) — the two statuses are already doing different jobs in this API; the frontend's Axios interceptor keys its refresh-and-retry logic specifically off `401`, never `403`, for exactly this reason.

### Clock skew

`Microsoft.Identity.Web`'s JWT validation applies a default 5-minute clock-skew allowance when checking `exp` — an access token can be honored for up to 5 minutes past its nominal 15-minute lifetime if the app server's clock is slightly ahead of Entra's. This is a validation-side tolerance only; it doesn't change what the frontend stores as the token's expiry (see [token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md) for how the client tracks `expiresAt`), so the two clocks being generously forgiving of each other is a safety margin, not something either side's logic depends on.

### Refresh-token rotation

Each refresh returns a **new** refresh token alongside the new access token. Entra does **not** revoke the old one when it is used ([Microsoft docs](https://learn.microsoft.com/entra/identity-platform/refresh-tokens)), so two refreshes at the same moment do no harm. The client is still expected to discard the old token: `next-auth`'s `jwt` callback persists the new one.

### When refresh fails

A refresh token stops working when it expires, the user changes or resets their password, or their sessions are revoked. The frontend detects the failure (a `RefreshAccessTokenError` flag on the session, see [token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md)) and forces a full sign-out back through the OIDC flow at the top of this doc — the same redirect-to-Entra a first-time sign-in uses, not a special "session expired" page of its own. The 7-day session limit takes the same path.

## What changes in existing docs

- The MVP doc's "Auth: Azure AD B2C or Auth0" line becomes "Auth: Microsoft Entra External ID."
- `database/migrations/V1__initial_schema.sql`'s `AspNetUsers` FK target is renamed to `Users` (a shadow profile table, not an ASP.NET Identity store) — see the note in [../database/schema.md](../database/schema.md).
- The sign-in page is restyled through Company branding in the external tenant; Google and Apple are Phase 2 (see above).
- The Azure resource diagram's "Azure AD B2C" box becomes "Microsoft Entra External ID" — see [../../diagrams/azure-infrastructure.md](../diagrams/azure-infrastructure.md).
