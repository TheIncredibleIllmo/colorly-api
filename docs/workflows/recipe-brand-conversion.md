# Workflow: Convert Existing Recipe to Target Brand

Moved from the original MVP doc; updated to route through the Wolverine pipeline ([../docs/architecture/backend-architecture.md](../architecture/backend-architecture.md)). Still shown as synchronous here since a single recipe's ingredient list is small enough to convert inline — see [../docs/architecture/messaging.md](../architecture/messaging.md) for when this instead gets queued (a recipe with a large ingredient count, or a batch conversion of many recipes at once). Recipes are private (pendings #49), so a user can only convert their own recipe; the recipe read is owner-scoped. Also updated: `targetBrand` (a hardcoded string enum) is now `targetBrandId`, a real FK into the new `Brands` table — see [../docs/database/schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column).

> **Current implementation:** the API is built: `GET /api/v1/recipes/{id}/convert?targetBrandId=`, synchronous, behind the `RecipeConversion.Enabled` [feature flag](../architecture/feature-flags.md) (on in `appsettings.json`; 503 when off). The queued path (`RecipeConversion.AsyncViaQueue`), the web screens and the SignalR completion event are not built.

```mermaid
sequenceDiagram
    participant User
    participant App as NextJS App
    participant API as .NET Backend
    participant Pipeline as Endpoint (validator + handler)
    participant DB as SQL Server

    User->>App: Views one of their own recipes
    App->>API: GET /api/v1/recipes/42 (Bearer token)
    API->>Pipeline: GetRecipeHandler.Handle(query)
    Pipeline->>DB: EXEC sp_GetRecipeById @RecipeId=42, @UserId=<caller oid>
    DB-->>Pipeline: Recipe { name, ingredients[] } (no row if it isn't the caller's → 404)
    Pipeline-->>API: RecipeDto with PaintIds
    API-->>App: RecipeDto
    App->>App: Display recipe + "Convert" button

    User->>App: Selects "Convert to Vallejo" (Dropdown populated by GET /api/v1/brands, not a hardcoded list)
    User->>App: Clicks "Generate Equivalents"

    App->>API: GET /api/v1/recipes/42/convert?targetBrandId=2
    API->>Pipeline: ConvertRecipeHandler.Handle(query)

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
    API->>Pipeline: CreateRecipeHandler.Handle(command)
    Pipeline->>DB: EXEC sp_CreatePaintRecipe
    DB-->>Pipeline: New RecipeId
    Pipeline-->>API: RecipeDto
    API-->>App: Success
```

**When nothing is very close**, `sp_FindEquivalentPaints` still returns the target brand's nearest paint, marked `PoorMatch`. The app should flag that ingredient before the user saves. A target brand with no paints returns nothing, and saving must not produce ratios that no longer add up to 1.0.

## How the API handles it

- **Owner only.** The recipe is read through the owner-scoped `sp_GetRecipeById`, so someone else's recipe, a deleted one and a missing one are all 404, and an Admin gets no exception: converting is working with a recipe, not reading it for support.
- **Target brand.** `targetBrandId` is required and must be an active brand from `GET /brands`; missing, unknown or retired is a 400.
- **Per ingredient**, in the recipe's order and with its ratio and order unchanged, the nearest paint of the target brand by ΔE2000 comes back as `equivalentPaint` (brand, category, name, color, ΔE, `confidence`, `matchQuality`). A paint the recipe already holds from the target brand maps to itself. A paint an Admin deleted is left out of the conversion (its line is hidden from the recipe), and a deleted paint is never offered as the answer.
- **Two flags on the result** save the client from reading every ingredient: `hasPoorMatch` (some equivalent is `PoorMatch`) and `isComplete` (every ingredient has an equivalent; false when the target brand has no paints).
- **Saving is the client's step.** The endpoint stores nothing. The client posts the converted ingredients to `POST /recipes`, which checks the ratios as for any recipe. Two ingredients can map to the same target paint; the recipe then lists that paint twice, which is allowed.
