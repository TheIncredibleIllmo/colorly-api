# Workflow: Browse Paints and Open a Paint

The public landing page (`/[locale]`): a paint grid with a brand filter, and a detail panel with the closest paints in other brands. No sign-in needed. Screen details: [mvp-mockup-spec.md](../frontend/mvp-mockup-spec.md#1-home--paint-browse--locale-public).

> **Current implementation:** `GET /api/v1/paints` (brand filter, `skip`/`take`), `GET /api/v1/paints/{id}` and `GET /api/v1/brands` are built and read SQL Server. Text search (`q`) is ignored until [Meilisearch](../architecture/search-strategy.md) is added. `topEquivalencies` is always empty: the endpoint still reads the unused `PaintEquivalencies` table. There is no finish filter in the API, although the screen spec shows one. The web screen is not built.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Opens the home page
    App->>API: GET /api/v1/brands
    API->>DB: EXEC sp_ListBrands
    App->>API: GET /api/v1/paints?skip=0&take=20
    API->>DB: EXEC sp_ListPaints
    DB-->>API: One page of paints + total
    API-->>App: { items, total }

    opt Filters by brand
        User->>App: Picks a brand
        App->>API: GET /api/v1/paints?brand=Vallejo
    end

    User->>App: Taps a paint
    App->>API: GET /api/v1/paints/{id}
    API->>DB: EXEC sp_GetPaintById
    alt Paint exists
        API->>DB: Closest paints of other brands to this color (ΔE2000)
        DB-->>API: Up to 3 equivalents
        API-->>App: PaintDetailDto (with topEquivalencies)
        App->>User: Detail panel
    else Removed or unknown
        API-->>App: 404
    end
```

## Rules

- Removed paints and paints of inactive brands never appear. Discontinued paints do, with a tag.
- "Similar in other brands" is worked out when the detail opens, like [camera match](camera-color-match.md) but starting from the paint's own color. `sp_FindEquivalentPaints` cannot leave out a brand yet. The section is hidden when nothing is close enough.
- Signed-in users can also [favorite a paint](favorites.md) or [add it to Existences](scan-to-existences.md#managing-the-list) from the detail panel.
