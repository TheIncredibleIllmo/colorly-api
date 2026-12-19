# Backend Architecture: Vertical Slice Architecture + CQRS

Resolves pendings #3 ("CQRS and a mediator") and #22 ("implement Vertical Slice" for the backend). The two aren't separate decisions — Vertical Slice Architecture (VSA) is the *folder/project organization* counterpart to CQRS as the *runtime pattern*. CQRS without vertical slices still tends to accumulate shared `Services/`, `Repositories/`, `Controllers/` folders organized by technical layer; vertical slices without CQRS have no consistent shape for what goes inside each slice. Together, both problems solve each other.

## Decision: no mediator; endpoints call their handlers (2026-12-18)

Each endpoint validates its message and calls the slice's static handler directly. There is no mediator or message bus in the request path. This replaced Wolverine, which itself had replaced MediatR in the first draft (MediatR 13+ is commercially licensed).

**Why Wolverine went.** Wolverine was chosen because it is a mediator *and* a message bus with an Azure Service Bus transport and a SQL Server outbox. The API used only the mediator part: `InvokeAsync`, FluentValidation before the handler, a SQL retry policy, and sending `ImportCatalogBatch` to one queue. The outbox and Wolverine-hosted consumers were never built, and the consumers are Azure Functions. What it cost:

- **Memory and start-up.** By default it compiles handler glue code with Roslyn in every host, and that memory is never freed. The integration tests start a host per test, so the test process reached 3.6 GB and CI swapped and hung (PR #22). The fix, pre-generated code (PR #23), added `./scripts/codegen.sh` after every handler change, a CI check, service-location rules the generated code had to follow, and JasperFx's command runner in `Program.cs`.
- **Per-call overhead** for no feature in use: each `InvokeAsync` resolved the generated handler, built an execution context and resolved services by service location.

**What the app needs, short and mid term.** About 35 request/response use cases, each one stored procedure call or a few. One queue now (catalog import) and possibly a second (recipe conversion), both consumed by Azure Functions. Mid term ([messaging.md](messaging.md)): an outbox only if a write and its message must be atomic, trace propagation through the queue, and import progress for the web app. None of these needs a mediator: Functions are the consumers, the Service Bus SDK propagates the trace context itself, and an outbox is one table written by the stored procedure plus a relay.

**Options compared.**

| | Wolverine (with pre-generated code) | Source-generated mediator ([Mediator](https://github.com/martinothamar/Mediator), MIT) | **Direct calls (chosen)** |
|---|---|---|---|
| Cost per request | Handler lookup, context, service location | A generated `switch`, close to a direct call | A static method call |
| Start-up and memory | Generated code to load; Roslyn if not pre-generated | Nothing at run time | Nothing at run time |
| Ceremony | `codegen.sh`, CI check, service-location rules | Handler classes implementing `IRequestHandler<,>`, pipeline behaviors | One validation line in the endpoint; one filter for retries |
| Queues | Built in | Not covered: `ServiceBusSender` anyway | `ServiceBusSender` |
| Dependencies | WolverineFx ×4, JasperFx, Roslyn | One package | None |

A source-generated mediator is nearly as fast, but it would turn every static handler into a class and move validation and retries into pipeline behaviors: the same two concerns that one line and one filter already cover. Direct calls are the fastest option and the simplest to read: the endpoint shows exactly which services the handler takes. Minimal APIs' Request Delegate Generator also builds the parameter binding at compile time, so no endpoint is compiled at start-up.

**What replaced each Wolverine feature.**

| Was (Wolverine) | Now |
|---|---|
| `IMessageBus.InvokeAsync<Result<T>>(message, ct)` | `await {UseCase}Handler.Handle(message, services..., ct)`; the endpoint lambda takes the services as parameters |
| `WolverineFx.FluentValidation` threw `ValidationException`, mapped to 400 by `GlobalExceptionHandler` | `await validator.ProblemIfInvalidAsync(message, ct) ?? ...` returns the same 400 `ValidationProblem` without an exception (`Common/Cqrs/Validation.cs`); validators are registered by an assembly scan |
| `Policies.OnException<SqlException>(SqlErrors.IsTransient).RetryWithCooldown(50, 100, 250 ms)` | `TransientSqlRetryFilter` on the versioned route group: the same errors and pauses (`Common/Resilience/`) |
| `PublishAsync(new ImportCatalogBatch(...))` to the Service Bus transport | `CatalogImportSender`, a `ServiceBusSender` that sends the batches in as few round trips as the size limit allows (`Features/Admin/`) |
| Pre-generated handler code, `./scripts/codegen.sh`, CI check, `TypeLoadMode` | Removed |

Not changed: Minimal API + `IEndpoint` + API versioning, the Result pattern, FluentValidation validators, Dapper + stored procedures, the static handlers and the one-file-per-use-case layout. The `ICommand` / `IQuery` markers stay for naming and the architecture tests.

**Revisit** if the app ever needs many in-process consumers of one event, sagas, or scheduled messages inside the API. Then compare a source-generated mediator and a messaging library again; do not bring a mediator back only for symmetry.

## What changes from the original design

The original MVP doc used a straight layered architecture: `Minimal API → Service layer (IPaintService, IRecipeService, IColorMatchingService) → Repository layer (Dapper) → SQL Server`, organized in folders by technical role (`Controllers/`, `Services/`, `Repositories/`, `DTOs/`). That collapses into two changes that reinforce each other:

1. **CQRS** — every use case becomes a single command/query message and handler; the Minimal API endpoint's only job is to build the message, validate it, call the handler and return the result.
2. **Vertical Slice folder structure, one file per use case** — code is organized by *feature*, and each use case is a single file containing everything it needs: the command/query, its FluentValidation validator, its handler, and its endpoint mapping. A change to "convert a recipe" touches one file, not four.

## Folder structure

> **Separate folder, separate repo.** The application structure must be handled as two separate folders backed by two separate GitHub repos, not a monorepo. This backend tree lives in its own folder and its own repo, **`colorly-api`**. The frontend lives in **`colorly-web`**, with its own folder and its own repo (see [colorly-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/folder-structure.md)). Nothing in the backend tree may reference frontend files by relative path, and the reverse also holds. See [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo) for the full rationale.

```
colorly-api/
  Colorly.Api/
    Features/
      Paints/
        SearchPaints.cs        # Query + Handler + Endpoint — no validator needed, all inputs are optional filters
        GetPaintDetail.cs      # Query + Handler + Endpoint — includes topEquivalencies (sp_GetTopEquivalencies), see docs/database/schema.md
        MatchColor.cs          # Query + Handler + Endpoint
        CreatePaint.cs         # Command + Validator + Handler + Endpoint — Admin only
        UpdatePaint.cs         # Command + Validator + Handler + Endpoint — Admin only
        FavoritePaint.cs       # Command + Handler + Endpoint — PUT /users/me/favorite-paints/{paintId}, idempotent (sp_AddFavoritePaint)
        UnfavoritePaint.cs     # Command + Handler + Endpoint — DELETE, hard delete (sp_RemoveFavoritePaint)
        ListFavoritePaints.cs  # Query + Handler + Endpoint — joins UserFavorites against vw_ActivePaints, see docs/database/schema.md
        LookupPaint.cs         # Query + Validator + Handler + Endpoint — GET /paints/lookup by barcode (normalized GTIN) or brand + code; see docs/architecture/existences.md
        IdentifyPaint.cs       # Command + Validator + Handler + Endpoint — one photo → Azure AI Document Intelligence (prebuilt-read) → brand-code tokens → candidates
      Inventory/               # the user's Existences (owned paints) — see docs/architecture/existences.md
        AddToInventory.cs      # Command + Handler + Endpoint — PUT /users/me/inventory/{paintId}, idempotent
        RemoveFromInventory.cs # Command + Handler + Endpoint — DELETE, hard delete
        ListInventory.cs       # Query + Handler + Endpoint — one query returns swatch, name, brand, brand code, isFavorite
      Brands/
        ListBrands.cs          # Query + Handler + Endpoint — backs the brand dropdown on Create Recipe, the Admin add/edit-paint form, and recipe conversion's target-brand selector
        CreateBrand.cs         # Command + Validator + Handler + Endpoint — Admin only
        UpdateBrand.cs         # Command + Validator + Handler + Endpoint — Admin only; a rename re-syncs the brand's search documents
        UploadBrandLogo.cs     # Command + Validator + Handler + Endpoint — Admin only; WebP in the brand-logos blob container
        BrandWrites.cs, BrandLogos.cs  # shared by the three above: DTO, slug rules, logo store and image processing
      Recipes/                 # every recipe is private to its owner — see docs/database/schema.md ("Recipe visibility")
        CreateRecipe.cs        # Command + Validator + Handler + Endpoint
        ListMyRecipes.cs       # Query + Handler + Endpoint — the caller's own recipes, SQL Server (sp_ListUserRecipes), no search index
        GetRecipe.cs           # Query + Handler + Endpoint — owner (or Admin) only, 404 otherwise
        UpdateRecipe.cs        # Command + Validator + Handler + Endpoint — owner only
        DeleteRecipe.cs        # Command + Handler + Endpoint — owner only, soft delete
        ConvertRecipe.cs       # Query + Handler + Endpoint — owner only
      Users/
        UploadProfilePhoto.cs  # Command + Validator + Handler + Endpoint — see docs/architecture/user-avatar-storage.md
        EraseOwnAccount.cs     # Command + Handler + Endpoint — GDPR erasure, see docs/auth/authentication-strategy.md
      System/
        GetVersion.cs          # Query + Handler + Endpoint — anonymous GET /version (build version, commit, environment), unversioned path; see docs/devops/versioning.md
      Admin/
        SearchUsers.cs         # Query + Handler + Endpoint
        AssignRole.cs          # Command + Validator + Handler + Endpoint
        SuspendUser.cs         # Command + Handler + Endpoint — sets Users.IsDeleted only, no cascade; see docs/database/schema.md
        RestoreUser.cs         # Command + Handler + Endpoint — clears IsDeleted unless the owner erased the account
        StartCatalogImport.cs  # Command + Validator + Handler + Endpoint — CSV upload, queued in batches
        GetCatalogImport.cs    # Query + Handler + Endpoint — totals and failed rows
        ReindexSearch.cs       # Command + Handler + Endpoint — rebuilds the Meilisearch paints index, see docs/architecture/search-strategy.md
    Common/
      Cqrs/                  # empty ICommand / IQuery markers, and Validation.cs (ProblemIfInvalidAsync, the validator scan), see below
      Endpoints/             # IEndpoint + MapEndpoints() — self-registering routes, see below
      Resilience/            # TransientSqlRetryFilter, on every API route — see "Pipeline" below
      Contracts/             # DTOs shared by 2+ slices (e.g. PaintDto, used by both SearchPaints and MatchColor)
      Extensions/            # ResultExtensions.ToHttpResult()
      Results/               # Result<T>, Error, ErrorType — see "Error handling: the Result pattern" below
      ErrorHandling/         # GlobalExceptionHandler (IExceptionHandler) — catches what Result doesn't
      Identity/              # UserProvisioningMiddleware — creates the Users row on first sign-in, refreshes Email; see docs/auth/authentication-strategy.md
    Program.cs
  Colorly.ServiceDefaults/   # AddColorlyTelemetry(): OpenTelemetry for the API and the Functions worker; see docs/observability/telemetry-strategy.md
```

Each feature file is a **vertical slice**: it owns its request/response shape, its validation rules, its handler, and its own endpoint route registration, all in one place — no jumping between four files to read one use case end to end. Nothing outside `Common/` is shared by default — that's the point. A developer working on `ConvertRecipe.cs` never has to open a shared `RecipeService.cs` that also contains `CreateRecipe` and `UpdateRecipe` logic; the slice is the unit of change, review, and (mostly) testing.

## CQRS markers (`Common/Cqrs/`)

No interface is needed on a message or a handler: the endpoint calls the handler by name. `Common/Cqrs/` keeps two **empty** markers, purely for naming and for the architecture tests, and the validation helper:

```csharp
// Common/Cqrs/Markers.cs
public interface ICommand;   // mutates state
public interface IQuery;     // never mutates state
```

A command record declares `: ICommand`, a query record `: IQuery`; neither affects dispatch. They are what the "queries never mutate state" and "commands don't leak into query handlers" NetArchTest rules key off — see [../testing/testing-strategy.md](../testing/testing-strategy.md).

**Handler conventions (enforced by the `.claude/rules/` files and the architecture tests):**

- One handler per message, in the same file as the message.
- Handlers are `public static class {UseCase}Handler` with `public static async Task<Result<T>> Handle(TMessage message, <services...>, CancellationToken ct)`. Static handlers avoid allocations and make dependencies explicit as parameters; the endpoint lambda declares the same services and Minimal APIs resolve them from DI per request.
- A handler **returns `Result` / `Result<T>`** and is called only by its endpoint. A handler does not call another slice's handler. Messages that go out to a queue (see [messaging.md](messaging.md)) are separate message types in `Colorly.Core`, consumed by Azure Functions.
- When the message has a validator, the endpoint runs it first: `await validator.ProblemIfInvalidAsync(message, ct) ?? (await Handler.Handle(...)).ToHttpResult()`. Validate the message the handler receives, after the route values and the caller's id are set on it.

## Self-registering endpoints (`Common/Endpoints/`)

Every slice's Endpoint class implements `IEndpoint`; a single reflection-based scan at startup finds and maps all of them, replacing a hand-maintained list of `MapXEndpoints()` calls. `IEndpoint` itself is unchanged by API versioning below — `MapEndpoint` still takes a plain `IEndpointRouteBuilder`, since a versioned `RouteGroupBuilder` (see below) implements that same interface:

```csharp
// Common/Endpoints/IEndpoint.cs
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
```

```csharp
// Program.cs
var app = builder.Build();
app.MapEndpoints();
app.MapHealthChecks("/health/live", ...); // see docs/observability/health-checks.md
app.Run();
```

A new use case's route is live the moment its file exists — nothing to remember to register centrally. This is a direct payoff of one-file-per-use-case: the Endpoint class is guaranteed to be sitting right next to the Command/Query it maps, so there's no separate `*Endpoint.cs` to lose track of.

**Signed-in routes:** a slice that works on the caller's own data implements `IUserEndpoint`. It is mapped into a group that requires a signed-in user, so a missing token is 401, and the handler takes the user id from the token (`user.UserId()`), never from the request.

**Admin routes:** an Admin-only slice implements `IAdminEndpoint` instead of `IEndpoint`. It is mapped into a group that requires the `Admin` policy (a signed-in user with the `Admin` app role), in every environment.

## API versioning: URL-segment, via `Asp.Versioning.Http`

`EndpointExtensions.MapEndpoints()` (above) is also where every route picks up its version — a single versioned route group is built once, and every self-registered `IEndpoint` maps *relative* to it, so no individual slice hardcodes `/api` or a version number itself:

```csharp
// Common/Endpoints/EndpointExtensions.cs
public static class EndpointExtensions
{
    public static void MapEndpoints(this WebApplication app)
    {
        var versionSet = app.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1.0))
            .ReportApiVersions()   // adds an api-supported-versions response header — see api-contract.md
            .Build();

        // Every slice maps a route relative to this group (e.g. "/recipes", not "/api/v1/recipes") —
        // the group itself supplies both the "/api" prefix and the version segment. See
        // docs/api/api-contract.md ("Versioning") for why URL-segment, not a header/query-string reader.
        var api = app.MapGroup("/api/v{version:apiVersion}")
            .WithApiVersionSet(versionSet)
            .RequireRateLimiting("default"); // baseline for every route; a slice overrides this on its own MapEndpoint call where a stricter policy applies — see rate-limiting-and-cors.md

        var endpoints = typeof(Program).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IEndpoint).IsAssignableFrom(t))
            .Select(Activator.CreateInstance)
            .Cast<IEndpoint>();

        foreach (var endpoint in endpoints)
            endpoint.MapEndpoint(api);   // api is a RouteGroupBuilder, which implements IEndpointRouteBuilder
    }
}
```

```csharp
// Program.cs
builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1.0);
        options.ReportApiVersions = true;
        // No AssumeDefaultVersionWhenUnspecified — the version segment is a required part of
        // the URL template ("/api/v{version:apiVersion}/..."), so there's no "unspecified" case
        // to assume a default for; every request already names its version explicitly.
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";      // produces "v1", not "v1.0" or "1"
        options.SubstituteApiVersionInUrl = true; // so Scalar/OpenAPI show the real "/api/v1/..." path
    });
```

Every existing slice's `MapEndpoint` changes in exactly one way: the route template drops the `/api` prefix it used to hardcode, since the group now supplies `/api/v{version:apiVersion}` — `app.MapPost("/api/recipes", ...)` becomes `app.MapPost("/recipes", ...)`, resolving to the identical live route (`/api/v1/recipes`) it always meant to be, just no longer written out by hand in twenty different files. See the updated `CreateRecipeEndpoint`/`MatchColorEndpoint` examples below.

## Architecture distribution: traditional layers, mapped onto VSA

For anyone coming from a layered `Controllers/Services/Repositories` background: this isn't a five-layer architecture with layer folders cutting across every feature — there's still exactly one `Features/{Area}/{UseCase}/` folder per use case. But the *concerns* those layers named still exist; they just live inside the slice instead of in a shared folder:

| Traditional layer | Where it lives here |
|---|---|
| **API layer** | The `IEndpoint` class inside the slice's single file — Minimal API route mapping, request/response schema, runs the validator, calls the handler and nothing else |
| **Domain objects** | The `ICommand`/`IQuery` records and DTOs in `Common/Contracts/` — plain data carriers, not a rich domain model with behavior. This is a CRUD-shaped app: business rules live in the handler, not on the object, so don't expect an aggregate-root/entity-with-methods design here |
| **Services** (business logic) | The slice's own static `*Handler` class — one handler is one use case's business logic, the equivalent of a single method on a traditional service class, without a shared service class also holding unrelated methods |
| **Repositories** (data access) | Dapper calls made directly inside the handler by default; a shared `IRepository` interface in `Common/Contracts/` only when 2+ slices need the identical query — see "When a repository is still justified" below |
| **Database** | SQL Server via stored procedures — see [../database/schema.md](../database/schema.md) |

This table is an onboarding aid, not a second architecture decision — it maps vocabulary, not folders.

## What's genuinely shared (`Common/`) vs. what looks shared but isn't

- **Truly shared**: the validation helper and the transient-SQL retry filter (see "Pipeline" below) apply to every slice uniformly, so they live in `Common/Cqrs/` and `Common/Resilience/`. Same for `Common/Cqrs/`'s marker interfaces and `Common/Endpoints/`'s registration scan — infrastructure every slice depends on, owned by none of them.
- **Looks shared, isn't**: `PaintDto` appears in both `SearchPaints` and `MatchColor` responses, so it lives in `Common/Contracts/` — but this is the *only* kind of sharing that belongs there. Resist the urge to promote a repository, a "helper," or a partial handler method to `Common/` just because two slices look similar today; per the rule in [CLAUDE.md](../devops/dev-environment-standards.md#claudemd-files), a repository abstraction only gets introduced once at least two slices genuinely need the identical query (e.g. both `GetRecipeQuery` and `ConvertRecipeQuery` reading "recipe with ingredients" — see "Layering" below), not pre-emptively.

## Commands vs. queries

| Use case | Kind | File |
|---|---|---|
| Explore the catalog: paints with filters, marks and paging | Query | `Features/Paints/SearchPaints.cs` |
| Explore: brands with counts; a brand's categories | Query | `Features/Explore/ListExploreBrands.cs`, `Features/Explore/GetExploreBrand.cs` |
| The evaluated feature flags | Query | `Features/FeatureFlags/GetFeatureFlags.cs` |
| A brand's category names (paint form suggestions) | Query | `Features/Brands/ListBrandCategories.cs` |
| Get a single paint's detail (incl. the 5 closest equivalents in other brands) | Query | `Features/Paints/GetPaintDetail.cs` |
| Match color via camera RGB input | Query | `Features/Paints/MatchColor.cs` |
| List brands (for dropdowns) | Query | `Features/Brands/ListBrands.cs` |
| Favorite a paint | Command | `Features/Paints/FavoritePaint.cs` |
| Unfavorite a paint | Command | `Features/Paints/UnfavoritePaint.cs` |
| List own favorite paints | Query | `Features/Paints/ListFavoritePaints.cs` |
| Look up a paint by barcode or brand code | Query | `Features/Paints/LookupPaint.cs` |
| Identify a paint from a photo of its code (OCR) | Command | `Features/Paints/IdentifyPaint.cs` — a command, not a query: it calls a billed external service and logs |
| Add a paint to Existences | Command | `Features/Inventory/AddToInventory.cs` |
| Remove a paint from Existences | Command | `Features/Inventory/RemoveFromInventory.cs` |
| List own Existences | Query | `Features/Inventory/ListInventory.cs` |
| Create a paint recipe | Command | `Features/Recipes/CreateRecipe.cs` |
| List own recipes | Query | `Features/Recipes/ListMyRecipes.cs` |
| Get one of own recipes | Query | `Features/Recipes/GetRecipe.cs` |
| Update own recipe | Command | `Features/Recipes/UpdateRecipe.cs` |
| Delete own recipe | Command | `Features/Recipes/DeleteRecipe.cs` |
| Convert own recipe to target brand | Query | `Features/Recipes/ConvertRecipe.cs` |
| Upload a profile photo | Command | `Features/Users/UploadProfilePhoto.cs` |
| Create a paint (Admin) | Command | `Features/Paints/CreatePaint.cs` |
| Edit a paint (Admin) | Command | `Features/Paints/UpdatePaint.cs` |
| Search/list users (Admin) | Query | `Features/Admin/SearchUsers.cs` |
| Assign a user role (Admin) | Command | `Features/Admin/AssignRole.cs` |
| Suspend a user (Admin) | Command | `Features/Admin/SuspendUser.cs` |
| Restore a suspended user (Admin) | Command | `Features/Admin/RestoreUser.cs` |
| Add a brand (Admin) | Command | `Features/Brands/CreateBrand.cs` |
| Edit a brand (Admin) | Command | `Features/Brands/UpdateBrand.cs` |
| Upload a brand's logo (Admin) | Command | `Features/Brands/UploadBrandLogo.cs` |
| Erase own account (GDPR) | Command | `Features/Users/EraseOwnAccount.cs` |
| Rebuild the paint search index (Admin) | Command | `Features/Admin/ReindexSearch.cs` |
| Import paints from CSV (Admin) | Command | `Features/Admin/StartCatalogImport.cs` |
| Catalog import result (Admin) | Query | `Features/Admin/GetCatalogImport.cs` |

Queries never mutate state and are safe to cache (see [caching-strategy.md](caching-strategy.md)); commands go through the same path every time: validation, then the handler, with the transient-SQL retry around the endpoint.

## Example: a complete slice — `Features/Recipes/CreateRecipe.cs`

One file, four parts, in the order a reader hits them: what comes in, what makes it valid, what it does, how it's reached over HTTP.

```csharp
// Features/Recipes/CreateRecipe.cs

public record CreateRecipeCommand(
    string UserId,
    string Name,
    string? Description,
    List<RecipeIngredientDto> Ingredients) : ICommand;

public class CreateRecipeValidator : AbstractValidator<CreateRecipeCommand>
{
    public CreateRecipeValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(128);  // PaintRecipes.Name NVARCHAR(128)
        RuleFor(c => c.Ingredients).NotEmpty();
        RuleFor(c => c.Ingredients.Sum(i => i.Ratio))
            .Equal(1.0m)
            .WithMessage("Ingredient ratios must sum to 1.0.");
    }
}

public static class CreateRecipeHandler
{
    // The endpoint calls this directly. IDbConnection arrives as a method parameter, not a constructor-injected field.
    public static async Task<Result<int>> Handle(CreateRecipeCommand command, IDbConnection db, CancellationToken ct)
    {
        // Ingredients travel as a table-valued parameter so the recipe row + all its ingredient
        // rows insert inside ONE transaction, inside the stored procedure itself — see
        // "Multi-statement consistency" in docs/database/schema.md for why this isn't an
        // IDbTransaction opened here instead.
        var ingredientsTable = new DataTable();
        ingredientsTable.Columns.Add("PaintId", typeof(int));
        ingredientsTable.Columns.Add("Ratio", typeof(decimal));
        ingredientsTable.Columns.Add("Order", typeof(short));
        foreach (var i in command.Ingredients)
            ingredientsTable.Rows.Add(i.PaintId, i.Ratio, i.Order);

        var parameters = new DynamicParameters();
        parameters.Add("UserId", command.UserId);
        parameters.Add("Name", command.Name);
        parameters.Add("Description", command.Description);
        parameters.Add("Ingredients", ingredientsTable.AsTableValuedParameter("RecipeIngredientTableType"));
        parameters.Add("RecipeId", dbType: DbType.Int32, direction: ParameterDirection.Output);

        await db.ExecuteAsync(new CommandDefinition(
            "sp_CreatePaintRecipe", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return Result<int>.Success(parameters.Get<int>("RecipeId"));
    }
}

public class CreateRecipeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/recipes", async (CreateRecipeCommand command, IValidator<CreateRecipeCommand> validator, IDbConnection db, CancellationToken ct) => // relative — the versioned group supplies "/api/v1", see "API versioning" above
                await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CreateRecipeHandler.Handle(command, db, ct)).ToHttpResult(StatusCodes.Status201Created))
            .WithName("CreateRecipe")
            .WithTags("Recipes")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithOpenApi(); // see docs/api/openapi-tooling.md for why every endpoint declares this
}
```

The endpoint runs `CreateRecipeValidator` before `CreateRecipeHandler.Handle()`; an invalid command never reaches the handler, and the response is a 400 `ValidationProblem` listing every failed rule. The handler never validates input shape itself. `ToHttpResult()` is the same `Common/Extensions/ResultExtensions` method every endpoint uses — see "Error handling: the Result pattern" below. Note the id type: the handler returns `Result<int>`, not `Result<Guid>` — every primary key in this schema is either an `INT IDENTITY` or the Entra `oid` string (see [../database/schema.md](../database/schema.md)), so handlers return whatever the schema actually uses, not a Guid by default.

A query slice is the same shape, minus the validator when there's nothing worth validating beyond what the model binder already guarantees:

```csharp
// Features/Paints/MatchColor.cs

public record MatchColorQuery : IQuery { public required int R { get; init; } public required int G { get; init; } public required int B { get; init; } }

public static class MatchColorHandler
{
    public static async Task<Result<IReadOnlyList<PaintMatchDto>>> Handle(MatchColorQuery query, IDbConnection db, CancellationToken ct)
    {
        var matches = await db.QueryAsync<PaintMatchDto>(
            new CommandDefinition(
                "sp_FindEquivalentPaints",
                new { RgbR = query.R, RgbG = query.G, RgbB = query.B, Take = 10 },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        // An empty match list is a valid outcome, not a failure — MatchColor has no "not found" case to report
        return Result<IReadOnlyList<PaintMatchDto>>.Success(matches.ToList());
    }
}

public class MatchColorEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/paints/match-color", async (MatchColorQuery query, IDbConnection db, CancellationToken ct) => // relative — see "API versioning" above
                (await MatchColorHandler.Handle(query, db, ct)).ToHttpResult())
            .WithName("MatchColor")
            .WithTags("Paints")
            .Produces<IReadOnlyList<PaintMatchDto>>(StatusCodes.Status200OK)
            .WithOpenApi();
}
```

Both files are picked up automatically by `Common/Endpoints/EndpointExtensions.MapEndpoints()` — nothing to register in `Program.cs`.

## Dependency injection lifetimes

Stated explicitly, since getting this wrong (particularly `IDbConnection` as anything longer-lived than Scoped) is a real bug class — a Singleton `SqlConnection` shared across concurrent requests corrupts query results under load, in a way that's obvious in production and easy to miss in local testing with one user:

| Type | Lifetime | Why |
|---|---|---|
| `IDbConnection` | **Scoped** | One connection per HTTP request — never Singleton (shared-state corruption under concurrent requests) or Transient (opens a new physical connection more often than necessary; ADO.NET's own connection pooling already handles reuse underneath a Scoped registration) |
| `*Handler` classes | Static (no lifetime) | Dependencies are method parameters, resolved by the endpoint from the request's scope, so a Scoped `IDbConnection` is always the request's own |
| Validators | Singleton | Registered by `AddValidators` (assembly scan); they hold no state and take only singletons (`TimeProvider`) |
| `IDistributedCache` (Redis client) | Singleton | The Redis connection multiplexer is thread-safe and designed to be shared — see [caching-strategy.md](caching-strategy.md) |
| `TimeProvider` | Singleton | Stateless wrapper around the system clock (`TimeProvider.System`) — safe to share across every request. See "Time" below; a test replaces this registration with a `FakeTimeProvider`, it doesn't need a shorter runtime lifetime. |

```csharp
// Program.cs
builder.Services.AddScoped<IDbConnection>(sp => new SqlConnection(builder.Configuration.GetConnectionString("ColorlyDb")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddValidators(typeof(Program).Assembly); // see "Pipeline" below
```

## Time: inject `TimeProvider`, never call `DateTime.Now`/`DateTime.UtcNow` directly

**Rule**: any C# code in this project that needs "the current time" takes a `TimeProvider` via DI and calls `timeProvider.GetUtcNow()` — never `DateTime.Now`, `DateTime.UtcNow`, or `DateTimeOffset.Now`/`UtcNow` directly in a handler, validator, or any other class this project owns.

**Use the BCL's own `TimeProvider` (.NET 8+), not a hand-rolled interface.** An earlier draft of this rule considered a custom `ITimeProvider`/`IClock` abstraction — the kind of thing many older .NET codebases hand-roll for exactly this reason — but .NET has shipped precisely this abstraction since .NET 8 (this project targets .NET 10, see [dotnet-aspire.md](dotnet-aspire.md)), with first-class DI support and an official testing package. Writing a bespoke wrapper around a solved problem the framework already ships would be the same mistake [camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/camera-color-extraction.md) and [search-strategy.md](search-strategy.md) both already argue against elsewhere in this doc set (OpenCV.js for pixel averaging, a custom `ITimeProvider` for the system clock) — reaching for a bigger or more novel tool than a solved problem needs.

```csharp
// Program.cs
builder.Services.AddSingleton(TimeProvider.System); // the real implementation — see DI lifetimes above
```

```csharp
// Anywhere "now" is needed — a handler method parameter like any other dependency
public static class SomeHandler
{
    public static async Task<Result> Handle(SomeCommand command, IDbConnection db, TimeProvider timeProvider, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow(); // DateTimeOffset, already UTC — see database/schema.md's UTC-only rule
        // ...
    }
}
```

**Why this matters beyond style — it's what makes time-dependent logic actually unit-testable.** A handler that calls `DateTime.UtcNow` directly can't be unit-tested against a specific instant (a message queued "at midnight," a token "about to expire," a rate-limit window boundary) without the test's pass/fail depending on when it happens to run. `Microsoft.Extensions.TimeProvider.Testing`'s `FakeTimeProvider` fixes this by making time an injectable, advanceable test double, the same way `IDbConnection`/`IDistributedCache` are already fakeable via DI:

```csharp
// Colorly.Api.Tests/Features/Whatever/SomeHandlerTests.cs — see testing-strategy.md
var fakeTime = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-15T00:00:00Z"));
var result = await SomeHandler.Handle(command, mockDb.Object, fakeTime, CancellationToken.None); // static handlers are plain functions — no object to construct

fakeTime.Advance(TimeSpan.FromMinutes(10)); // deterministic — no Task.Delay, no flaky real-clock test
```

**Where this rule does *not* apply: database timestamps.** `CreatedAt`/`UpdatedAt`/`DeletedAt`/`SavedAt` columns (see [schema.md](../database/schema.md#timestamps-always-utc-never-local-server-time)) are set by `GETUTCDATE()` inside the stored procedure itself, not passed in as a C# `DateTimeOffset` parameter — that's the existing, correct pattern (one clock, the database's own, for every row it writes; no clock-skew question between an app server and the DB server), and `TimeProvider` doesn't change it. This rule is about C#-side logic that reasons about time *without* a database write in the same breath — the concrete case already in this doc set is the message idempotency timestamp in [messaging.md](messaging.md#topology), constructed when a handler publishes a Service Bus message, not when a row is written.

## Pipeline: validation, retries and tracing (the one cross-cutting layer)

There is no runtime pipeline of behaviors. The three concerns the MediatR draft had as behaviors are:

```csharp
// 1. Validation: in the endpoint, before the handler (Common/Cqrs/Validation.cs).
app.MapPost("/paints", async (CreatePaintCommand command, IValidator<CreatePaintCommand> validator,
        IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
    await validator.ProblemIfInvalidAsync(command, ct)          // null when valid, else the 400 ValidationProblem
        ?? (await CreatePaintHandler.Handle(command, db, cache, search, ct)).ToHttpResult(StatusCodes.Status201Created));

// 2. Resilience: one endpoint filter on the versioned group (Common/Endpoints/EndpointExtensions.cs).
var api = app.MapGroup("/api/v{version:apiVersion}")
    .WithApiVersionSet(versions)
    .AddEndpointFilter<TransientSqlRetryFilter>();   // SqlErrors.IsTransient; pauses of 50, 100 and 250 ms

// 3. Registration (Program.cs): every AbstractValidator<T> in the assembly, as a singleton.
builder.Services.AddValidators(typeof(Program).Assembly);
```

**What replaced each behavior:**

| MediatR behavior | Now | Notes |
|---|---|---|
| `LoggingBehavior` | ASP.NET Core's request logging and its OpenTelemetry HTTP span | A handler is a method call inside the request span; there is no separate message span to export |
| `ValidationBehavior` | `ProblemIfInvalidAsync` in the endpoint | Returns the 400 directly, no exception. The same response shape `GlobalExceptionHandler` produced before |
| `ResilienceBehavior` (Polly) | `TransientSqlRetryFilter` | The exact transient-error filter from [resiliency.md](resiliency.md) (`SqlErrors.IsTransient`). It reruns the endpoint, which is safe because each step of a handler is one stored procedure that owns its transaction. Outbound HTTP resilience (`AddStandardResilienceHandler`) is unaffected |

**PII rule**: never log a whole command or query object. A future edit that adds an endpoint filter that logs `{@Message}`, or `Log.Information("Handling {@Request}", message)`, would write `Users.Email`/`Username` into Seq/Application Insights for `CreateRecipeCommand`, `AssignRoleCommand`, etc. Log the message **type name** and named non-PII fields (`message.RecipeId`, not `message`). The `dotnet-modernization-reviewer` agent checks for it.

## Error handling: the Result pattern

Every handler returns `Result<TResponse>` (or non-generic `Result` for commands with no payload, e.g. `FavoritePaintCommand`) instead of throwing for outcomes the caller should expect — not found, a business rule violation, an ownership check that fails. Exceptions are reserved for what's genuinely exceptional: bugs, and infrastructure failures that survive the [resilience pipeline](resiliency.md)'s retries. This keeps handlers free of try/catch pyramids and keeps the retry policy doing exactly one job — retrying transient `SqlException`s — without a Result ever swallowing the exception it's supposed to see.

```csharp
// Common/Results/Result.cs
public enum ErrorType { Validation, NotFound, Conflict, Unauthorized, Unexpected }

public readonly record struct Error(string Code, string Message, ErrorType Type)
{
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
}

public class Result<T>
{
    public bool IsSuccess { get; }
    public T? Value { get; }
    public Error? Error { get; }

    private Result(bool isSuccess, T? value, Error? error) => (IsSuccess, Value, Error) = (isSuccess, value, error);

    public static Result<T> Success(T value) => new(true, value, null);
    public static Result<T> Failure(Error error) => new(false, default, error);
}
```

**Specific — inside each slice's handler.** A handler returns a failure `Result` for the errors that are specific to *its* domain logic, the same place it already owns everything else about that use case:

```csharp
// Features/Recipes/ConvertRecipe.cs — Handler excerpt
public static class ConvertRecipeHandler
{
    public static async Task<Result<ConvertedRecipeDto>> Handle(ConvertRecipeQuery request, IDbConnection db, CancellationToken ct)
    {
        var recipe = await db.QuerySingleOrDefaultAsync<RecipeDto>(/* ... */);
        if (recipe is null)
            return Result<ConvertedRecipeDto>.Failure(
                Error.NotFound("Recipe.NotFound", $"Recipe {request.RecipeId} does not exist."));

        // ... conversion logic
        return Result<ConvertedRecipeDto>.Success(converted);
    }
}
```

Input-shape validation is different: a slice still owns *what* is invalid (the validator rules live in that use case's single file), but the endpoint runs the validator before the handler and answers the 400 `ValidationProblem` itself (`ProblemIfInvalidAsync`), listing every failed rule by property; a `Result` with `ErrorType.Validation` produces the same response shape for one rule. `Error.Validation` stays available for rules a handler can only check after reading data (e.g. "this paint is already in the recipe").

**Global — turning a `Result` into an HTTP response.** Endpoints don't hand-roll a status-code switch each time. One extension method, used identically by every slice, maps `ErrorType` → HTTP status + `ProblemDetails` in a single place:

```csharp
// Common/Extensions/ResultExtensions.cs
public static class ResultExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result) =>
        result.IsSuccess
            ? Results.Ok(result.Value)
            : result.Error!.Value.Type switch
            {
                ErrorType.Validation => Results.ValidationProblem(new Dictionary<string, string[]> { [result.Error.Value.Code] = [result.Error.Value.Message] }),
                ErrorType.NotFound => Results.Problem(result.Error.Value.Message, statusCode: StatusCodes.Status404NotFound),
                ErrorType.Conflict => Results.Problem(result.Error.Value.Message, statusCode: StatusCodes.Status409Conflict),
                ErrorType.Unauthorized => Results.Problem(result.Error.Value.Message, statusCode: StatusCodes.Status403Forbidden),
                _ => Results.Problem("An unexpected error occurred.", statusCode: StatusCodes.Status500InternalServerError)
            };
}
```

| `ErrorType` | HTTP status |
|---|---|
| `Validation` | 400 (`ValidationProblem`) |
| `NotFound` | 404 |
| `Conflict` | 409 |
| `Unauthorized` | 403 |
| `Unexpected` | 500 — in practice this branch is a safety net; genuinely unexpected failures never reach a `Result` at all (see below) |

**`403`, not `401`, is deliberate** — `ErrorType.Unauthorized` is a *domain* decision a handler makes (e.g. "you're not this recipe's owner"), which only happens once the caller is already known, i.e. already authenticated. A missing/invalid/expired token never gets this far at all: `Microsoft.Identity.Web`'s JWT bearer middleware rejects it with `401` ahead of routing, before any `IEndpoint` code runs. See [authentication-strategy.md](../auth/authentication-strategy.md#401-vs-403--two-different-failures-and-only-one-of-them-means-refresh-and-retry) for why the frontend's token-refresh-and-retry logic keys specifically off `401` and never touches this `403` path.

**Truly unexpected exceptions** — a bug, or an infrastructure failure that survives every retry of `TransientSqlRetryFilter` — are never wrapped in a `Result`; they propagate and are caught exactly once, globally, by ASP.NET Core's built-in `IExceptionHandler` (registered in `Program.cs`, no third-party middleware needed):

```csharp
// Common/ErrorHandling/GlobalExceptionHandler.cs
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        // An unreadable body or a missing required field: a client error, not a bug
        if (exception is BadHttpRequestException badRequest)
        {
            await TypedResults.Problem("The request could not be read.", statusCode: badRequest.StatusCode).ExecuteAsync(httpContext);
            return true;
        }

        logger.LogError(exception, "Unhandled exception on {Path}", httpContext.Request.Path);
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred."
        }, ct);
        return true;
    }
}
```

This is the same OpenTelemetry-backed logger the request span uses (see [telemetry-strategy.md](../observability/telemetry-strategy.md)), so an unhandled exception shows up in Seq with the same trace correlation as everything else — it doesn't need a separate error-tracking path.

## Runtime request flow (unchanged by the folder reorganization)

Vertical slicing changes *where code lives*, not *how a request flows at runtime* — the pipeline is identical to before:

```
API Layer (IEndpoint.MapEndpoint, in the slice's single file — auto-registered by Common/Endpoints/)
   │
   ▼
TransientSqlRetryFilter (Common/Resilience/) — reruns the endpoint after a transient SQL error
   │
   ▼
validator.ProblemIfInvalidAsync(message) — an invalid message answers 400 ValidationProblem here
   │
   ▼
Slice's own static *Handler.Handle (the only place that use case's business logic lives)
   │  returns Result<TResponse> — Success or a domain-specific Failure
   ▼
Endpoint calls result.ToHttpResult() — Common/Extensions/ResultExtensions.cs — same mapping for every slice
   │
   ▼
Dapper (IDbConnection) → SQL Server stored procedures

Anything that throws instead of returning a Result (bugs, exhausted retries) is caught once,
globally, by GlobalExceptionHandler — Common/ErrorHandling/ — never reaches the switch above.
```

## Pagination

Every list-returning slice (`SearchPaints`, `ListMyRecipes`, `ListFavoritePaints`, `ListInventory`, `SearchUsers`) takes `skip`/`take` and passes them straight through to whatever it queries — the actual paging work happens at the database, not in the handler. See ["Pagination" in schema.md](../database/schema.md#pagination-implemented-at-the-database-level-the-api-is-a-thin-passthrough) for the full reasoning (DB-level `OFFSET`/`FETCH` against an index that already matches the sort order, and why keyset/cursor pagination isn't needed at this project's data volumes).

## Paint search: Meilisearch finds the paints, SQL Server lists them

`SearchPaints`, `ListFavoritePaints` and `ListInventory` are still Dapper calls to stored procedures. What changed is the `q` filter: before calling the procedure, `PaintFilter.ApplyTextSearchAsync` asks `IPaintSearch` (a Meilisearch index, see [search-strategy.md](search-strategy.md)) which paints match the words, and passes the ids to the procedure, which applies every other filter, the sort and the paging. The handler asks for `IPaintSearch` like it asks for `IDbConnection`; with no engine configured, down, or finding nothing, it answers "no ids" and the procedure runs the plain SQL `LIKE`, so search is an improvement on top of SQL and never a requirement.

Writes go the other way: `CreatePaint`, `UpdatePaint` and the catalog import save to SQL Server first and then call `IPaintSearch.SyncAsync`, which re-reads those paints and updates the index. A failure there is logged and never fails the request. `MatchColor.cs` (camera color match) is unaffected: it is a numeric ΔE query against `Paints`, not text search. Recipes are not indexed: they are private, so `ListMyRecipes` reads the caller's own list from SQL.

## When a repository is still justified

Repository interfaces (`IRecipeRepository`, etc.) don't live in `Common/` by default and aren't created per-slice either — they're introduced only when two or more slices need the literal same query, at which point the interface goes in `Common/Contracts/` and both slices depend on it. Concretely: `GetRecipeQuery` (view your recipe) and `ConvertRecipeQuery` (convert it) both need the owner-scoped "recipe with its ingredients," so that specific read is the one candidate for a shared `IRecipeRepository.GetRecipeWithIngredientsAsync()` — every other data access stays inline in its own handler via Dapper directly.

## Testing implication

Test project structure mirrors `Features/` 1:1 (`Colorly.Api.Tests/Features/Paints/MatchColorTests.cs` for one use case's file, `Colorly.Api.IntegrationTests/` for the Testcontainers-backed suite), so a slice and its test are one file each, at matching relative paths in two different projects — see [../testing/testing-strategy.md](../testing/testing-strategy.md). The slice-isolation and Result-return rules described above aren't just convention: `Colorly.Api.Tests/Architecture/` enforces them as compiled `NetArchTest` checks in the same test run — see "Architectural tests" in [../testing/testing-strategy.md](../testing/testing-strategy.md#architectural-tests-netarchtest).

Updated C4 component diagram, now grouped by slice: [diagrams/component-diagram.md](../diagrams/component-diagram.md).
