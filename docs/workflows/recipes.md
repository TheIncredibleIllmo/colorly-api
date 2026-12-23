# Workflow: Create and Manage Recipes

A recipe is an ordered list of paints with ratios. Recipes are private to their owner. Screens: [My Recipes, Detail and Create](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#3-my-recipes--localerecipes-authenticated). Converting a recipe to another brand is a [separate workflow](recipe-brand-conversion.md).

> **Current implementation:** the API and `colorly-web` Recipes screens (create, view, edit, delete, list your own recipes, and brand conversion) are built and covered by E2E tests ([recipe-brand-conversion.md](recipe-brand-conversion.md)).

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Opens My Recipes
    App->>API: GET /api/v1/recipes?skip=0&take=20
    API->>DB: EXEC sp_ListUserRecipes (caller's id from the token)
    API-->>App: Own recipes, newest first, with swatches and ingredient count

    User->>App: New recipe: name, paints, ratios
    App->>API: POST /api/v1/recipes
    API->>API: Validate
    API->>DB: EXEC sp_CreatePaintRecipe (one transaction)
    API-->>App: 201 RecipeDto

    User->>App: Edits it
    App->>API: PUT /api/v1/recipes/{id}
    API->>DB: EXEC sp_UpdateRecipe (replaces the ingredients)
    alt Caller owns it
        API-->>App: 200 RecipeDto
    else Not theirs, or removed
        API-->>App: 404
    end

    User->>App: Deletes it and confirms
    App->>API: DELETE /api/v1/recipes/{id}
    API->>DB: EXEC sp_DeleteRecipe (soft delete)
    API-->>App: 204 (404 if not theirs)
```

## Rules

- Ratios must add up to 1.0.
- The name holds up to 128 characters and the description up to 1,024. Any character is allowed, so brand and range names with apostrophes, `&` or accents work. Longer values are rejected, never cut.
- Someone else's recipe returns `404`, never `403`. An Admin can read any recipe but not change it.
- A paint an Admin deletes is hidden from the recipes that use it. The recipe stays, with the ingredients that are left or none, and says how many were hidden (`missingIngredients` on the recipe and on its list card). The ratios of what is left no longer add up to 1; the owner fixes that when editing, and saving the recipe clears the notice. The hidden lines stay in the database until the purge, which must keep the notice alive by recording how many it removed.

## How the API handles it

- **`predictedHex`** is the color the mix should give, worked out as described in [color-ideas.md](color-ideas.md#how-a-mix-is-predicted). It is a guide. It is null while a paint is missing.
- **`inExistences`** on each ingredient says whether you own the paint; `POST /users/me/shopping-list/from-recipes` puts the ones you don't on your [shopping list](shopping-list.md).
- **Validation** (400 with a message per field): name required, up to 128 characters; description up to 1,024; 1 to 20 ingredients; each ratio above 0 and at most 1 with at most two decimals; the ratios add up to exactly 1.0; each ingredient has its own `order`. A paint id that does not exist is a 400 on `Ingredients`, and nothing is saved.
- **Owner** is always the token's user. A `userId` in the body is ignored.
- **Read one**: the owner, or an Admin, gets the recipe with each paint in full and in order. Anyone else gets 404. Update and delete are owner only, so an Admin gets 404 on them.
- **The list** returns `ingredientCount` and `swatches` (the paints' hex codes, in order) on each recipe, so a card needs no second call. The total comes back as a second result set from the procedure. Ingredients are read from the paints table, so a removed paint still shows.
