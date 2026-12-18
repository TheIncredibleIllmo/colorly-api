# Backend Architecture: Vertical Slice Architecture + CQRS/Wolverine

Resolves pendings #3 ("CQRS and a mediator") and #22 ("implement Vertical Slice" for the backend). The two aren't separate decisions — Vertical Slice Architecture (VSA) is the *folder/project organization* counterpart to CQRS as the *runtime pattern*. CQRS without vertical slices still tends to accumulate shared `Services/`, `Repositories/`, `Controllers/` folders organized by technical layer; vertical slices without CQRS have no consistent shape for what goes inside each slice. Together, both problems solve each other.

## Decision: Wolverine, not MediatR

The first draft of this doc used MediatR. It was replaced by **Wolverine** (`WolverineFx`, MIT license, JasperFx; at the time of this decision v6.48.3, released 2026-10-09, targeting .NET 9 and .NET 10) for these reasons:

- **Licensing.** MediatR 13+ is commercially licensed and 12.x gets no further updates. Wolverine is MIT with optional paid support.
- **It already covers the second half of this design.** [messaging.md](messaging.md) needs a Service Bus publisher, retries and an outbox. Wolverine is a mediator *and* a message bus with transports (including Azure Service Bus) and a SQL Server-backed durable inbox/outbox, so in-process commands and out-of-process messages share one handler model instead of MediatR plus a hand-rolled `ServiceBusSender`.
- **Lower ceremony for vertical slices.** Handlers are discovered by convention (a class suffixed `Handler` with a `Handle` method; the first parameter is the message). No `IRequestHandler<,>` interface, and dependencies arrive as method parameters, which suits "one file per use case".

What changes in practice (details in the sections below):

| Was (MediatR) | Now (Wolverine) |
|---|---|
| `ICommandHandler<TCommand, T>` / `IQueryHandler<,>` class implementing `Handle` | Static class `{UseCase}Handler` with a convention-based `Handle` method; services are method parameters |
| `ISender.Send(command)` | `IMessageBus.InvokeAsync<Result<T>>(command, ct)` |
| `IPipelineBehavior` chain (Logging → Validation → Resilience) | Wolverine's generated-code middleware: `WolverineFx.FluentValidation` for validation, error-handling policies for transient-failure retries, built-in OpenTelemetry for tracing |
| Validation failure short-circuits to `Result.Failure` | Validation failure throws `ValidationException`, which `GlobalExceptionHandler` maps to a 400 (see "Error handling") |
| `AddMediatR(...)` assembly scan | `builder.Host.UseWolverine(...)` |
| Generic `ICommand<T>` / `IQuery<T>` markers over `IRequest<T>` | Plain records, optionally tagged with empty `ICommand` / `IQuery` markers so the architecture tests can still tell them apart |

Not changed: Minimal API + `IEndpoint` + API versioning, the Result pattern, FluentValidation validators, Dapper + stored procedures, and the one-file-per-use-case layout. **`Wolverine.Http` is deliberately not adopted**: the versioned route group, OpenAPI metadata, rate-limit policies and Scalar setup in this doc and in [../api/openapi-tooling.md](../api/openapi-tooling.md) all assume ordinary Minimal API endpoints, and Wolverine is used purely behind them as the mediator. Revisit only if the endpoint-to-handler indirection starts to feel like ceremony.

### Under review: Wolverine may be replaced mid-term (2026-12-18)

Wolverine caused the CI failures of PR #22. In its default mode (`TypeLoadMode.Dynamic`) it compiles handler code with Roslyn in every host it starts, and that memory is never freed. The integration tests start a host per test, so the test process reached 3.6 GB; on the 7 GB hosted agent, next to SQL Server and the Service Bus emulator, runs swapped, took over 15 minutes or never finished. The fix (pre-generated code, see "Pre-generated handler code" below) works: CI went back to about 6 minutes with no warnings. It also adds a standing cost: `./scripts/codegen.sh` after every handler change, a CI check, service lifetimes the generated code must not depend on, and JasperFx's command runner in `Program.cs`.

Meanwhile the reasons for choosing Wolverine are mostly unused. The API uses it as a mediator (`InvokeAsync`), for FluentValidation before the handler, for the SQL retry policy, and to send `ImportCatalogBatch` to one queue. The durable outbox and Wolverine-hosted consumers in [messaging.md](messaging.md) are not built, and the consumers are Azure Functions.

**So we may remove Wolverine mid-term.** Decide before the next messaging work (the recipe-conversion queue or the outbox spike):

- **Keep it** if the durable outbox and Wolverine-hosted consumers are going to be built.
- **Otherwise replace it** with one of:
  - a source-generated mediator such as [Mediator](https://github.com/martinothamar/Mediator) (MIT), which keeps `Send`, with validation and retries as pipeline behaviors;
  - no mediator: endpoints call the static handlers directly, FluentValidation runs as an endpoint filter, retries use Polly, and a `ServiceBusSender` sends the import batches.

Either way the change is mechanical, because handlers are already static methods with their services as parameters. Until it is decided, new code follows the Wolverine conventions in this document.

## What changes from the original design

The original MVP doc used a straight layered architecture: `Minimal API → Service layer (IPaintService, IRecipeService, IColorMatchingService) → Repository layer (Dapper) → SQL Server`, organized in folders by technical role (`Controllers/`, `Services/`, `Repositories/`, `DTOs/`). That collapses into two changes that reinforce each other:

1. **CQRS via Wolverine** — every use case becomes a single command/query message and handler; the Minimal API endpoint's only job is to dispatch it and return the result.
2. **Vertical Slice folder structure, one file per use case** — code is organized by *feature*, and each use case is a single file containing everything it needs: the command/query, its FluentValidation validator, its handler, and its endpoint mapping. A change to "convert a recipe" touches one file, not four.

## Folder structure

> **Separate folder, separate repo.** The application structure must be handled as two separate folders backed by two separate GitHub repos, not a monorepo. This backend tree lives in its own folder and its own repo, **`colorly-api`**. The frontend lives in **`colorly-web`**, with its own folder and its own repo (see [../frontend/folder-structure.md](../frontend/folder-structure.md)). Nothing in the backend tree may reference frontend files by relative path, and the reverse also holds. See [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo) for the full rationale.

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
        StartCatalogImport.cs  # Command + Validator + Handler + Endpoint — CSV upload, queued in batches
        GetCatalogImport.cs    # Query + Handler + Endpoint — totals and failed rows
        ReindexSearch.cs       # Command + Handler + Endpoint — rebuilds the Meilisearch paints index, see docs/architecture/search-strategy.md
    Common/
      Cqrs/                  # empty ICommand / IQuery marker interfaces (no handler interfaces — Wolverine finds handlers by convention), see below
      Endpoints/             # IEndpoint + MapEndpoints() — self-registering routes, see below
      Wolverine/             # WolverineSetup.cs (UseWolverine options: FluentValidation, retry policies, codegen) — the only genuinely cross-slice pipeline code, see "Pipeline" below
      Contracts/             # DTOs shared by 2+ slices (e.g. PaintDto, used by both SearchPaints and MatchColor)
      Extensions/            # ResultExtensions.ToHttpResult()
      Results/               # Result<T>, Error, ErrorType — see "Error handling: the Result pattern" below
      ErrorHandling/         # GlobalExceptionHandler (IExceptionHandler) — catches what Result doesn't
      Identity/              # UserProvisioningMiddleware — creates the Users row on first sign-in, refreshes Email; see docs/auth/authentication-strategy.md
    ServiceDefaults/         # Aspire's AddServiceDefaults() — health checks, OpenTelemetry defaults; see docs/architecture/dotnet-aspire.md
    Program.cs
```

Each feature file is a **vertical slice**: it owns its request/response shape, its validation rules, its handler, and its own endpoint route registration, all in one place — no jumping between four files to read one use case end to end. Nothing outside `Common/` is shared by default — that's the point. A developer working on `ConvertRecipe.cs` never has to open a shared `RecipeService.cs` that also contains `CreateRecipe` and `UpdateRecipe` logic; the slice is the unit of change, review, and (mostly) testing.

## CQRS markers (`Common/Cqrs/`)

Wolverine doesn't need any interface on a message or a handler: a message is any type, and a handler is any class suffixed `Handler` (or `Consumer`) with a public `Handle`/`HandleAsync` method whose first parameter is the message. The only things kept in `Common/Cqrs/` are two **empty** markers, purely for naming and for the architecture tests:

```csharp
// Common/Cqrs/Markers.cs
public interface ICommand;   // mutates state
public interface IQuery;     // never mutates state
```

A command record declares `: ICommand`, a query record `: IQuery`; neither affects dispatch. They are what the "queries never mutate state" and "commands don't leak into query handlers" NetArchTest rules key off — see [../testing/testing-strategy.md](../testing/testing-strategy.md).

**Handler conventions (enforced by the `.claude/rules/` files and the architecture tests):**

- One handler per message, in the same file as the message. The default `MultipleHandlerBehavior` combines multiple handlers for one message type into a single logical handler, so a second handler for the same command is a bug here, not a feature.
- Handlers are `public static class {UseCase}Handler` with `public static async Task<Result<T>> Handle(TMessage message, <services...>, CancellationToken ct)`. Static handlers avoid allocations and make dependencies explicit as parameters. An instance handler with a primary constructor is fine when a handler has many collaborators.
- A handler **returns `Result` / `Result<T>`** and is only ever invoked **inline** through `IMessageBus.InvokeAsync<Result<T>>()`. Never `PublishAsync`/`SendAsync` a message that has a Result-returning handler: for a published message Wolverine treats a returned object as a cascading message, which a `Result` isn't. Messages that do go out to a queue (see [messaging.md](messaging.md)) are separate message types with handlers/consumers that return `void`/`Task`.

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
| **API layer** | The `IEndpoint` class inside the slice's single file — Minimal API route mapping, request/response schema, calls `IMessageBus.InvokeAsync<Result<T>>()` and nothing else |
| **Domain objects** | The `ICommand`/`IQuery` records and DTOs in `Common/Contracts/` — plain data carriers, not a rich domain model with behavior. This is a CRUD-shaped app: business rules live in the handler, not on the object, so don't expect an aggregate-root/entity-with-methods design here |
| **Services** (business logic) | The slice's own static `*Handler` class — one handler is one use case's business logic, the equivalent of a single method on a traditional service class, without a shared service class also holding unrelated methods |
| **Repositories** (data access) | Dapper calls made directly inside the handler by default; a shared `IRepository` interface in `Common/Contracts/` only when 2+ slices need the identical query — see "When a repository is still justified" below |
| **Database** | SQL Server via stored procedures — see [../database/schema.md](../database/schema.md) |

This table is an onboarding aid, not a second architecture decision — it maps vocabulary, not folders.

## What's genuinely shared (`Common/`) vs. what looks shared but isn't

- **Truly shared**: the Wolverine pipeline configuration (FluentValidation, retry policies, tracing — see "Pipeline" below) applies to every slice uniformly, so it lives in `Common/Wolverine/` and is registered once in `Program.cs`. Same for `Common/Cqrs/`'s marker interfaces and `Common/Endpoints/`'s registration scan — infrastructure every slice depends on, owned by none of them.
- **Looks shared, isn't**: `PaintDto` appears in both `SearchPaints` and `MatchColor` responses, so it lives in `Common/Contracts/` — but this is the *only* kind of sharing that belongs there. Resist the urge to promote a repository, a "helper," or a partial handler method to `Common/` just because two slices look similar today; per the rule in [CLAUDE.md](../devops/dev-environment-standards.md#claudemd-files), a repository abstraction only gets introduced once at least two slices genuinely need the identical query (e.g. both `GetRecipeQuery` and `ConvertRecipeQuery` reading "recipe with ingredients" — see "Layering" below), not pre-emptively.

## Commands vs. queries

| Use case | Kind | File |
|---|---|---|
| Explore the catalog: paints with filters, marks and paging | Query | `Features/Paints/SearchPaints.cs` |
| Explore: brands with counts; a brand's categories | Query | `Features/Explore/ListExploreBrands.cs`, `Features/Explore/GetExploreBrand.cs` |
| The evaluated feature flags | Query | `Features/FeatureFlags/GetFeatureFlags.cs` |
| A brand's category names (paint form suggestions) | Query | `Features/Brands/ListBrandCategories.cs` |
| Get a single paint's detail (incl. top 3 equivalencies) | Query | `Features/Paints/GetPaintDetail.cs` |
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
| Erase own account (GDPR) | Command | `Features/Users/EraseOwnAccount.cs` |
| Rebuild the paint search index (Admin) | Command | `Features/Admin/ReindexSearch.cs` |
| Import paints from CSV (Admin) | Command | `Features/Admin/StartCatalogImport.cs` |
| Catalog import result (Admin) | Query | `Features/Admin/GetCatalogImport.cs` |

Queries never mutate state and are safe to cache (see [caching-strategy.md](caching-strategy.md)); commands go through the full Wolverine pipeline (validation → retry policy → handler, traced end to end) every time.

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
    // Wolverine finds this by convention: class suffixed "Handler", first parameter is the message.
    // IDbConnection arrives as a method parameter, not a constructor-injected field.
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
        app.MapPost("/recipes", async (CreateRecipeCommand command, IMessageBus bus, CancellationToken ct) => // relative — the versioned group supplies "/api/v1", see "API versioning" above
                (await bus.InvokeAsync<Result<int>>(command, ct)).ToHttpResult())
            .WithName("CreateRecipe")
            .WithTags("Recipes")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithOpenApi(); // see docs/api/openapi-tooling.md for why every endpoint declares this
}
```

Wolverine's FluentValidation middleware (see "Pipeline" below) runs `CreateRecipeValidator` automatically before `CreateRecipeHandler.Handle()` — the endpoint and handler never call it directly. `ToHttpResult()` is the same `Common/Extensions/ResultExtensions` method every endpoint uses — see "Error handling: the Result pattern" below. Note the id type: the handler returns `Result<int>`, not `Result<Guid>` — every primary key in this schema is either an `INT IDENTITY` or the Entra `oid` string (see [../database/schema.md](../database/schema.md)), so handlers return whatever the schema actually uses, not a Guid by default.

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
        app.MapPost("/paints/match-color", async (MatchColorQuery query, IMessageBus bus, CancellationToken ct) => // relative — see "API versioning" above
                (await bus.InvokeAsync<Result<IReadOnlyList<PaintMatchDto>>>(query, ct)).ToHttpResult())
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
| `*Handler` classes | Static (no lifetime) | Wolverine handlers are static by default; dependencies are method parameters resolved per invocation. An instance handler is built by Wolverine's generated code per message, so it can safely take a Scoped `IDbConnection` (the unsafe direction — Singleton consuming Scoped — never arises) |
| `IDistributedCache` (Redis client) | Singleton | The Redis connection multiplexer is thread-safe and designed to be shared — see [caching-strategy.md](caching-strategy.md) |
| `TimeProvider` | Singleton | Stateless wrapper around the system clock (`TimeProvider.System`) — safe to share across every request. See "Time" below; a test replaces this registration with a `FakeTimeProvider`, it doesn't need a shorter runtime lifetime. |

```csharp
// Program.cs
builder.Services.AddScoped<IDbConnection>(sp => new SqlConnection(builder.Configuration.GetConnectionString("ColorlyDb")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Host.UseWolverine(opts => WolverineSetup.Configure(opts, builder.Environment)); // see "Pipeline" below
```

**Wolverine codegen caveat.** Wolverine generates the glue code that calls each handler and inlines constructor calls for known services. An "opaque" lambda registration with a Scoped or Transient lifetime, like the `IDbConnection` one above, forces it to fall back to service location. This is allowed but must be explicit: `WolverineSetup` calls `opts.CodeGeneration.AlwaysUseServiceLocationFor<IDbConnection>()`. The alternative, registering `SqlConnection` transparently, doesn't fit here because the connection string is read from configuration.

## Time: inject `TimeProvider`, never call `DateTime.Now`/`DateTime.UtcNow` directly

**Rule**: any C# code in this project that needs "the current time" takes a `TimeProvider` via DI and calls `timeProvider.GetUtcNow()` — never `DateTime.Now`, `DateTime.UtcNow`, or `DateTimeOffset.Now`/`UtcNow` directly in a handler, validator, or any other class this project owns.

**Use the BCL's own `TimeProvider` (.NET 8+), not a hand-rolled interface.** An earlier draft of this rule considered a custom `ITimeProvider`/`IClock` abstraction — the kind of thing many older .NET codebases hand-roll for exactly this reason — but .NET has shipped precisely this abstraction since .NET 8 (this project targets .NET 10, see [dotnet-aspire.md](dotnet-aspire.md)), with first-class DI support and an official testing package. Writing a bespoke wrapper around a solved problem the framework already ships would be the same mistake [camera-color-extraction.md](../frontend/camera-color-extraction.md) and [search-strategy.md](search-strategy.md) both already argue against elsewhere in this doc set (OpenCV.js for pixel averaging, a custom `ITimeProvider` for the system clock) — reaching for a bigger or more novel tool than a solved problem needs.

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

## Pipeline: Wolverine middleware, policies and tracing (the one cross-cutting layer)

Wolverine has no runtime `IPipelineBehavior` chain. It generates code per handler at startup, weaving in middleware, so the three concerns the MediatR draft had as behaviors become configuration in one file, `Common/Wolverine/WolverineSetup.cs`, instead of generic classes:

```csharp
// Common/Wolverine/WolverineSetup.cs
public static class WolverineSetup
{
    public static void Configure(WolverineOptions opts, IHostEnvironment env)
    {
        // 1. Validation — runs the use case's AbstractValidator<TMessage> (if one exists) before the handler.
        //    Failure throws FluentValidation.ValidationException; GlobalExceptionHandler maps it to a 400.
        opts.UseFluentValidation();   // WolverineFx.FluentValidation

        // 2. Resilience — retry transient Azure SQL errors only (40613, 40197, 10928, 10929, -2), never constraint
        //    violations or syntax errors. See resiliency.md. Only the retry-style policies apply to InvokeAsync.
        opts.Policies.OnException<SqlException>()
            .RetryWithCooldown(50.Milliseconds(), 100.Milliseconds(), 250.Milliseconds());

        // 3. The IDbConnection registration in Program.cs is a lambda — see "Wolverine codegen caveat". Services whose
        //    lifetime depends on configuration (IPaintSearch, IIdentityAdmin, IAvatarStore, ITextReader) are also
        //    resolved by service location, so the pre-generated code below works with either registration.
        opts.CodeGeneration.AlwaysUseServiceLocationFor<IDbConnection>();

        // 4. Pre-generated handler code (see below) instead of compiling at startup. Wolverine:TypeLoadMode overrides it.
        opts.CodeGeneration.TypeLoadMode = env.IsDevelopment() ? TypeLoadMode.Auto : TypeLoadMode.Static;
    }
}
```

Handlers are discovered from the application assembly automatically; there is no per-handler registration. `AddValidatorsFromAssembly()` still registers the `AbstractValidator<T>` classes that exist, and a message with no validator (e.g. `MatchColorQuery`) simply has no validation step.

**What replaced each behavior:**

| MediatR behavior | Wolverine equivalent | Notes |
|---|---|---|
| `LoggingBehavior` | Wolverine's built-in per-message logging and OpenTelemetry activities, exported by adding `.AddSource("Wolverine")` to the tracer (see [telemetry-strategy.md](../observability/telemetry-strategy.md)) | No custom class to maintain. Message handling shows as a span named after the message type, nested under the HTTP request span |
| `ValidationBehavior` | `opts.UseFluentValidation()` (`WolverineFx.FluentValidation`) | Throws `ValidationException` rather than returning `Result.Failure`; see "Error handling" below. A custom `IFailureAction<T>` can change what's thrown |
| `ResilienceBehavior` (Polly) | `opts.Policies.OnException<SqlException>().RetryWithCooldown(...)` | The exact transient-error-number filter from [resiliency.md](resiliency.md) must be applied through Wolverine's exception-filter overloads. If those can't express it, fall back to a shared `SqlRetry.ExecuteAsync` helper wrapping Dapper calls with the existing Polly pipeline. Outbound HTTP resilience (`AddStandardResilienceHandler`) is unaffected |

**PII rule (unchanged in spirit)**: never log a whole command or query object. A future edit that enables message-body logging, adds a middleware that logs `{@Message}`, or adds `Log.Information("Handling {@Request}", message)` would write `Users.Email`/`Username` into Seq/Application Insights for `CreateRecipeCommand`, `AssignRoleCommand`, etc. Log the message **type name** and named non-PII fields (`message.RecipeId`, not `message`). Any custom Wolverine middleware added later follows the same rule, and the `dotnet-modernization-reviewer` agent checks for it.

**Pre-generated handler code.** By default (`TypeLoadMode.Dynamic`) Wolverine compiles handler adapters with Roslyn in every host it starts. That is a cold-start cost in production, and in the integration tests, which start a host per test, it took several GB of memory that is never freed and made CI crawl. So the generated sources are committed in `Colorly.Api/Internal/Generated/WolverineHandlers` and compile into the assembly:

- `./scripts/codegen.sh` rewrites them; run it after adding a handler or changing what one takes, and commit the result. It runs `dotnet run --project Colorly.Api -- codegen write` (`Program.cs` runs a JasperFx command instead of the app only when the first argument is a command, not an option).
- Production and the integration tests use `TypeLoadMode.Static`: a handler with no generated code fails at startup, or in its test.
- Development (the AppHost) uses `TypeLoadMode.Auto`: missing code is compiled and also written to `Internal/Generated`, ready to commit.
- CI runs `./scripts/codegen.sh` after the build and fails if `Colorly.Api/Internal` changed. See [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md).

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

Input-shape validation is different: a slice still owns *what* is invalid (the validator rules live in that use case's single file), but a failure is signalled by Wolverine's FluentValidation middleware throwing `ValidationException` before the handler runs, not by a `Result.Failure`. `GlobalExceptionHandler` (below) turns that exception into the same 400 `ValidationProblem` response a `Result` with `ErrorType.Validation` produces. `Error.Validation` stays available for rules a handler can only check after reading data (e.g. "this paint is already in the recipe").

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

**`403`, not `401`, is deliberate** — `ErrorType.Unauthorized` is a *domain* decision a handler makes (e.g. "you're not this recipe's owner"), which only happens once the caller is already known, i.e. already authenticated. A missing/invalid/expired token never gets this far at all: `Microsoft.Identity.Web`'s JWT bearer middleware rejects it with `401` ahead of routing, before any `IEndpoint`/Wolverine code runs. See [authentication-strategy.md](../auth/authentication-strategy.md#401-vs-403--two-different-failures-and-only-one-of-them-means-refresh-and-retry) for why the frontend's token-refresh-and-retry logic keys specifically off `401` and never touches this `403` path.

**Truly unexpected exceptions** — a bug, or an infrastructure failure that survives every retry in the Wolverine retry policy — are never wrapped in a `Result`; they propagate and are caught exactly once, globally, by ASP.NET Core's built-in `IExceptionHandler` (registered in `Program.cs`, no third-party middleware needed):

```csharp
// Common/ErrorHandling/GlobalExceptionHandler.cs
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        // Thrown by Wolverine's FluentValidation middleware before the handler runs — a client error, not a bug
        if (exception is ValidationException validation)
        {
            var errors = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            await Results.ValidationProblem(errors).ExecuteAsync(httpContext);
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

This is the same OpenTelemetry-backed logger every Wolverine handler span already uses (see [telemetry-strategy.md](../observability/telemetry-strategy.md)), so an unhandled exception shows up in Seq with the same trace correlation as everything else — it doesn't need a separate error-tracking path.

## Runtime request flow (unchanged by the folder reorganization)

Vertical slicing changes *where code lives*, not *how a request flows at runtime* — the pipeline is identical to before:

```
API Layer (IEndpoint.MapEndpoint, in the slice's single file — auto-registered by Common/Endpoints/)
   │
   ▼
IMessageBus.InvokeAsync<Result<T>> → Wolverine generated pipeline — configured once in Common/Wolverine/
   │  (OpenTelemetry span → FluentValidation → SQL retry policy → handler)
   │  Validation failure throws ValidationException → GlobalExceptionHandler → 400 ValidationProblem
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
