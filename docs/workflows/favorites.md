# Workflow: Favorite Paints

Signed-in users heart paints and find them again under **Favorites** (`/[locale]/favorites`). Favorites hold paints, not recipes. Screen details: [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#6-favorite-paints--localefavorites-authenticated).

> **Current implementation:** all three API endpoints and the `colorly-web` Favorites screen (plus heart toggles across Explore/Existences) are built and covered by E2E tests.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Taps the heart on a paint
    App->>App: Fills the heart at once (optimistic)
    App->>API: PUT /api/v1/users/me/favorite-paints/{paintId}
    API->>DB: EXEC sp_AddFavoritePaint
    API-->>App: 204

    User->>App: Taps the filled heart
    App->>API: DELETE /api/v1/users/me/favorite-paints/{paintId}
    API->>DB: EXEC sp_RemoveFavoritePaint
    API-->>App: 204

    User->>App: Opens Favorites
    App->>API: GET /api/v1/users/me/favorite-paints?skip=0&take=20 (+ the filters)
    API->>DB: EXEC sp_ListFavoritePaints
    DB-->>API: Newest first
    API-->>App: Paints
```

## Filtering the list

The Favorites list takes the same filters as [Explore](explore.md#filters): `q` (name or brand code), `brandId`, `category`, `finish`, `colorFamily`, `discontinued` and `sort` (newest saved first by default, or `name`, `code`, `color`; `newest` is accepted too and is the default order). It adds one of its own, `owned`: `true` for the favorites already in the user's Existences, `false` for the ones still to buy. It is not cached (it changes with every heart); it is fast because every query starts from the user's own rows.

On the catalog list the app does not need this list to know which hearts to fill: `GET /api/v1/paints` marks each paint `isFavorite` and `inExistences` for a signed-in caller. This list marks its own paints the same way (`isFavorite` is always true, `inExistences` says whether the paint is also in Existences), so the package button on a favorite shows the truth.

## Rules

- Adding and removing are both idempotent.
- If a call fails, the app restores the heart and shows an error toast.
- A discontinued paint stays in the list with a tag. A removed paint drops out.
- Signed-out visitors don't see hearts.
- Adding a paint that doesn't exist, or was removed from the catalog, returns `404`.
- The list returns the paints and a total, newest first. `take` goes from 1 to 100 (20 by default).
