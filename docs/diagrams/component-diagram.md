# C4 Level 3: Component Diagram (Backend)

Replaces the original Service/Repository layered diagram with the Vertical Slice + CQRS shape (no mediator) described in [backend-architecture.md](../architecture/backend-architecture.md). Grouping here is by **feature slice** (`Features/Paints`, `Features/Recipes`), not by technical layer — each slice box below is one self-contained **file** (Command/Query + FluentValidation validator + Handler + `IEndpoint`, per "One use case, one file"), not a folder of several. Only representative slices are drawn; the full list is in backend-architecture.md. The `Features/Comments` slices were removed with the community features (pendings #49).

```mermaid
graph LR
    API["API Layer<br/>(every slice's IEndpoint is auto-registered by<br/>Common/Endpoints — nothing manual in Program.cs)"]

    subgraph Pipeline["Common/Resilience + Common/Cqrs — applies to every endpoint"]
        Logging["Request tracing<br/>(ASP.NET Core OTel spans + Serilog)"]
        Validation["UseFluentValidation()<br/>(runs the use case's AbstractValidator, if any; failure throws ValidationException)"]
        Resilience["Retry policy<br/>(RetryWithCooldown on transient SQL errors)"]
    end

    subgraph PaintsSlices["Features/Paints"]
        SearchSlice["SearchPaints.cs<br/>(Query + Handler + Endpoint)"]
        MatchSlice["MatchColor.cs<br/>(Query + Handler + Endpoint)"]
        FavoriteSlice["FavoritePaint.cs<br/>(Command + Handler + Endpoint)"]
        SaveSlice["CreatePaint.cs / UpdatePaint.cs<br/>(Admin; also the catalog import)"]
    end

    subgraph RecipesSlices["Features/Recipes (owner-only)"]
        CreateSlice["CreateRecipe.cs<br/>(Command + Validator + Handler + Endpoint)"]
        GetSlice["GetRecipe.cs<br/>(Query + Handler + Endpoint)"]
        ConvertSlice["ConvertRecipe.cs<br/>(Query + Handler + Endpoint)"]
    end

    subgraph Shared["Common/Contracts — the ONLY intentionally shared code"]
        RecipeRepo["IRecipeRepository<br/>(GetRecipeWithIngredients, owner-scoped —<br/>used by GetRecipe AND ConvertRecipe)"]
    end

    subgraph Stores["Data stores"]
        DBConn["IDbConnection<br/>(Dapper → SQL Server)"]
        Meili["IPaintSearch<br/>(Meilisearch: which paints match;<br/>SQL is the fallback)"]
    end

    subgraph Notify["Side Effects"]
        Bus["Service Bus publish<br/>(async conversion, catalog import)"]
    end

    API -->|Request| Logging --> Validation --> Resilience
    Resilience --> SearchSlice
    Resilience --> MatchSlice
    Resilience --> FavoriteSlice
    Resilience --> CreateSlice
    Resilience --> GetSlice
    Resilience --> ConvertSlice

    SearchSlice -->|Finds matching ids| Meili
    SearchSlice -->|Lists them| DBConn
    SaveSlice -->|Saves| DBConn
    SaveSlice -->|Then syncs the index| Meili
    MatchSlice -->|Calls| DBConn
    FavoriteSlice -->|Calls| DBConn
    CreateSlice -->|Calls| DBConn
    GetSlice -->|Uses| RecipeRepo
    ConvertSlice -->|Uses| RecipeRepo
    RecipeRepo -->|Calls| DBConn

    ConvertSlice -.->|When RecipeConversion.AsyncViaQueue is on| Bus
```

Note what's deliberately absent: no central `Services/` or `Repositories/` layer spanning all slices. `IRecipeRepository` is the one exception, justified in [backend-architecture.md](../architecture/backend-architecture.md) ("When a repository is still justified") because two slices — not one — need the identical read. SignalR isn't drawn here: the API doesn't push to it any more; the Azure Functions that finish async jobs do (see [realtime-signalr.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/realtime-signalr.md)).
