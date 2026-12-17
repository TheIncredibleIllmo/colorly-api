# Workflow: Create and Manage Recipes

A recipe is an ordered list of paints with ratios. Recipes are private to their owner. Screens: [My Recipes, Detail and Create](../frontend/mvp-mockup-spec.md#3-my-recipes--localerecipes-authenticated). Converting a recipe to another brand is a [separate workflow](recipe-brand-conversion.md).

> **Current implementation:** the tables and procedures exist. The endpoints and web screens are not built, and they need [sign-in](sign-in-and-account.md) first.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Opens My Recipes
    App->>API: GET /api/v1/recipes?skip=0&take=20
    API->>DB: EXEC sp_ListUserRecipes (caller's id from the token)
    API-->>App: Own recipes, newest first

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
- A paint later removed from the catalog stays in the recipes that use it, so ratios still add up.

## To settle when building

- **The API must validate the ratio total and the lengths**, so the user gets a clear message. The database rejects over-long values but does not check that ratios add up to 1.0.
- **The list has too little for the cards.** The screen spec shows ingredient swatches and a count on each recipe card. `sp_ListUserRecipes` returns no ingredients.
