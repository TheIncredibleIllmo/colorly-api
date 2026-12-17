# Workflow: Convert Existing Recipe to Target Brand

Moved from the original MVP doc; updated to route through the Wolverine pipeline ([../docs/architecture/backend-architecture.md](../architecture/backend-architecture.md)). Still shown as synchronous here since a single recipe's ingredient list is small enough to convert inline — see [../docs/architecture/messaging.md](../architecture/messaging.md) for when this instead gets queued (a recipe with a large ingredient count, or a batch conversion of many recipes at once). Recipes are private (pendings #49), so a user can only convert their own recipe; the recipe read is owner-scoped. Also updated: `targetBrand` (a hardcoded string enum) is now `targetBrandId`, a real FK into the new `Brands` table — see [../docs/database/schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column).

> **Current implementation:** not built. The procedures it reuses exist. It needs [sign-in](sign-in-and-account.md), [recipes](recipes.md) and the `RecipeConversion.Enabled` [feature flag](../architecture/feature-flags.md).

```mermaid
sequenceDiagram
    participant User
    participant App as NextJS App
    participant API as .NET Backend
    participant Pipeline as Wolverine Pipeline
    participant DB as SQL Server

    User->>App: Views one of their own recipes
    App->>API: GET /api/v1/recipes/42 (Bearer token)
    API->>Pipeline: InvokeAsync(GetRecipeQuery)
    Pipeline->>DB: EXEC sp_GetRecipeById @RecipeId=42, @UserId=<caller oid>
    DB-->>Pipeline: Recipe { name, ingredients[] } (no row if it isn't the caller's → 404)
    Pipeline-->>API: RecipeDto with PaintIds
    API-->>App: RecipeDto
    App->>App: Display recipe + "Convert" button

    User->>App: Selects "Convert to Vallejo" (Dropdown populated by GET /api/v1/brands, not a hardcoded list)
    User->>App: Clicks "Generate Equivalents"

    App->>API: GET /api/v1/recipes/42/convert?targetBrandId=2
    API->>Pipeline: InvokeAsync(ConvertRecipeQuery)

    loop For each ingredient paint
        Pipeline->>DB: EXEC sp_FindEquivalentPaints<br/>ingredient's RGB, @TargetBrandId=2
        DB-->>Pipeline: Equivalent paint + DeltaE
    end

    Pipeline->>Pipeline: Build ConvertedRecipeDto<br/>with confidence scores per ingredient
    Pipeline-->>API: ConvertedRecipeDto
    API-->>App: ConvertedRecipeDto

    App->>App: Render side-by-side comparison<br/>Original vs Converted
    App->>App: Show confidence % per ingredient

    User->>App: Clicks "Save Converted Recipe"
    App->>API: POST /api/v1/recipes { name, ingredients[] }
    API->>Pipeline: InvokeAsync(CreateRecipeCommand)
    Pipeline->>DB: EXEC sp_CreatePaintRecipe
    DB-->>Pipeline: New RecipeId
    Pipeline-->>API: RecipeDto
    API-->>App: Success
```

**When nothing is very close**, `sp_FindEquivalentPaints` still returns the target brand's nearest paint, marked `PoorMatch`. The app should flag that ingredient before the user saves. A target brand with no paints returns nothing, and saving must not produce ratios that no longer add up to 1.0.
