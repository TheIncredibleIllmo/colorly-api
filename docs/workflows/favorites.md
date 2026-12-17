# Workflow: Favorite Paints

Signed-in users heart paints and find them again under **Favorites** (`/[locale]/favorites`). Favorites hold paints, not recipes. Screen details: [mvp-mockup-spec.md](../frontend/mvp-mockup-spec.md#6-favorite-paints--localefavorites-authenticated).

> **Current implementation:** the three endpoints are built and need [sign-in](sign-in-and-account.md). The web screen is not built.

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
    App->>API: GET /api/v1/users/me/favorite-paints?skip=0&take=20
    API->>DB: EXEC sp_ListFavoritePaints
    DB-->>API: Newest first
    API-->>App: Paints
```

## Rules

- Adding and removing are both idempotent.
- If a call fails, the app restores the heart and shows an error toast.
- A discontinued paint stays in the list with a tag. A removed paint drops out.
- Signed-out visitors don't see hearts.
- Adding a paint that doesn't exist, or was removed from the catalog, returns `404`.
- The list returns the paints and a total, newest first. `take` goes from 1 to 100 (20 by default).
