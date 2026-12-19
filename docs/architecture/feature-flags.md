# Feature Flags: Azure App Configuration + Feature Management

New requirement, not in the original pendings list — added as pendings #20. Needed on both frontend and backend.

## Decision: Azure App Configuration + Feature Management

Chosen over the two alternatives considered (GrowthBook, Unleash) for the same reason Microsoft Entra External ID won over Keycloak for auth ([../auth/authentication-strategy.md](../auth/authentication-strategy.md)): it's a managed Azure service that slots into the stack that's already there (Terraform-provisioned, sits next to Key Vault, official `Microsoft.FeatureManagement` SDK) rather than a third-party vendor or another container to operate. The Free (F0) tier's request allowance is a non-issue here because flags are evaluated against a locally cached snapshot refreshed on an interval, not fetched per end-user request (see "Refresh strategy" below).

| Option | Cost / ops | Why chosen / not chosen |
|---|---|---|
| **Azure App Configuration** ✅ | Free tier covers MVP traffic; zero new infrastructure to run | Already-Azure stack, official .NET SDK, Terraform module trivially added alongside the others in [terraform-strategy.md](../infrastructure/terraform-strategy.md) |
| GrowthBook | Free Cloud tier is generous, or self-host | Also gives experimentation/A-B testing on top of flags if that's ever wanted — worth revisiting if the product grows into needing that, but it's a service outside Azure either way (cloud) or a container to run (self-hosted) |
| Unleash | Free forever, no caps | Same operational tradeoff pattern as Keycloak — full control, but another container to provision, patch, and back up for a small team |

## Backend integration

```csharp
// Program.cs
// App Configuration is used only where an endpoint is configured: the deployed dev and prod
// App Services (an app setting set by Terraform). A laptop has no AppConfig:Endpoint, so flags
// come from the FeatureManagement section of appsettings.json instead — see
// "Local development" below. Gated on the setting, not on IsDevelopment(), because the deployed
// dev App Service also runs as Development (see ../devops/environments.md) and must use App Configuration.
if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 } appConfigEndpoint)
{
    builder.Services.AddAzureAppConfiguration();
    builder.Configuration.AddAzureAppConfiguration(options =>
    {
        options.Connect(new Uri(appConfigEndpoint), new DefaultAzureCredential()) // Managed Identity, no connection string
               .UseFeatureFlags(flagOptions => flagOptions.SetRefreshInterval(TimeSpan.FromSeconds(30)));
    });
}
builder.Services.AddFeatureManagement(); // reads the FeatureManagement section, whichever provider filled it
```

Flags are checked via `IFeatureManager`, either directly in a handler (as a method parameter) or as an ASP.NET Core feature-gated endpoint filter — not as a filter on every route, since not every use case is behind a flag and forcing one through the pipeline for all requests would be overhead with no payoff:

```csharp
public static class ConvertRecipeHandler
{
    public static async Task<Result<ConvertedRecipeDto>> Handle(ConvertRecipeQuery request, IFeatureManager features, CancellationToken ct)
    {
        if (await features.IsEnabledAsync("RecipeConversion.AsyncViaQueue"))
        {
            // publish to Service Bus instead of computing inline — see docs/architecture/messaging.md
        }
        // ... existing synchronous path
    }
}
```

```csharp
// Gating a whole endpoint
app.MapGet("/recipes/{id}/convert", ConvertRecipe) // relative — see backend-architecture.md ("API versioning")
    .AddEndpointFilter(async (context, next) =>
    {
        var features = context.HttpContext.RequestServices.GetRequiredService<IFeatureManager>();
        return await features.IsEnabledAsync("RecipeConversion.Enabled")  // Phase 2 feature, shipped dark
            ? await next(context)
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    });
```

## Frontend integration

The browser never talks to Azure App Configuration directly — no connection string belongs in client-side code. Instead, the backend exposes a thin evaluated-flags endpoint, documented in [../api/api-contract.md](../api/api-contract.md):

```csharp
app.MapGet("/feature-flags", async (IFeatureManager features, HttpContext ctx) => // relative — see backend-architecture.md ("API versioning")
{
    var flagNames = new[] { "RecipeConversion.Enabled", "RecipeConversion.AsyncViaQueue", "Search.NewMatchAlgorithm" };
    var result = new Dictionary<string, bool>();
    foreach (var name in flagNames)
        result[name] = await features.IsEnabledAsync(name);
    return Results.Ok(result);
});
```

Naming convention: `{Domain}.{FlagName}` (e.g. `RecipeConversion.Enabled`, `Search.NewMatchAlgorithm`) so flags are grep-able alongside the feature area they gate, matching the namespacing already used for i18n message keys ([colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md)). This same list of names is what `FeatureFlagsDto` in the OpenAPI spec enumerates, so the frontend's typed flag names come from `openapi-typescript`, not a hand-duplicated list.

How the frontend fetches, caches, and gates UI on these flags is its own decision record, not sketched here — see [colorlyb-web/docs/feature-flags-consumption.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/feature-flags-consumption.md).

## Refresh strategy

A sentinel key (`Sentinel`) is watched with a short cache expiration (30s); the SDK only re-pulls the full flag set when the sentinel's value changes, keeping steady-state request volume against App Configuration minimal — this is what keeps the Free tier viable even under production load, not just during MVP.

## Local development

> **Current implementation:** `Microsoft.FeatureManagement` is wired to the `FeatureManagement` section of the committed `Colorlyb.Api/appsettings.json`, which holds all three flags (`RecipeConversion.Enabled` on, the other two off). The convert handler checks `RecipeConversion.Enabled` through `IFeatureManager` and answers 503 when it is off. `GET /api/v1/feature-flags` is built (`Features/FeatureFlags/`): anonymous, no database, and it returns every flag in `Flags.Names` as a name → boolean map, so a flag missing from configuration reads `false` and a key nobody listed is never shown. Adding a flag means adding it to `Flags.Names` and to `FeatureFlagsDto` together. Azure App Configuration is not built.

Local development reads flags from **`appsettings.json`**, not from Azure App Configuration. `Microsoft.FeatureManagement` reads the `FeatureManagement` configuration section regardless of which provider filled it, so handler code, `IFeatureManager` calls and the `/api/v1/feature-flags` endpoint are identical locally and in Azure; only the source of the values differs:

```json
// Colorlyb.Api/appsettings.json (committed — flag values are not secrets)
{
  "FeatureManagement": {
    "RecipeConversion.Enabled": true,
    "RecipeConversion.AsyncViaQueue": false,
    "Search.NewMatchAlgorithm": false
  }
}
```

Each developer can flip a flag for themselves without affecting anyone else, either by editing this file locally (don't commit a personal flip) or with a User Secrets override (`dotnet user-secrets set "FeatureManagement:Search.NewMatchAlgorithm" true`). The trade-off is that the local file can drift from the flags defined in the dev App Configuration store: when a flag is added, add it to both in the same PR. Automated tests do not read App Configuration either; they register in-memory flag values.

| Where it runs | Flag source |
|---|---|
| Laptop (`Development`, no `AppConfig:Endpoint`) | `appsettings.json` (+ optional User Secrets override) |
| Deployed `dev` App Service | Azure App Configuration, dev store |
| Deployed `prod` App Service | Azure App Configuration, prod store |

## Flag lifecycle discipline

Removing a flag follows the same expand/contract discipline as a destructive DB migration ([../database/migration-strategy.md](../database/migration-strategy.md)): ship the code with the flag fully rolled out and stable first, then remove the flag check from code in a separate deploy, then delete the flag definition from App Configuration — never delete the flag in the same deploy that removes the code path checking it, since a rollback would then have no flag to fall back on.

## Provisioning

Added as a new Terraform module (`app-configuration`) alongside the others. The module also sets the API App Service's `AppConfig__Endpoint` app setting and grants its Managed Identity **App Configuration Data Reader** on that environment's store; no developer role is needed, since laptops don't read the store. See the updated module list in [../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md).
