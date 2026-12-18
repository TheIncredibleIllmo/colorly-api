# Workflow: Explore the Catalog

The public landing page and the way into the catalog (`/[locale]/explore`). Three levels, each one tap from the last: **brands**, then a brand's **categories** (its ranges: Vallejo's Model Color, Game Color, Xpress Color and Inks; Citadel's Base, Layer and Shade), then the **paints** of one category, as a filterable list like the Existences list. Opening a paint shows its detail and its closest paints in other brands. No sign-in needed; signed-in users also see which paints they favorited or own. Screen details: [mvp-mockup-spec.md](../frontend/mvp-mockup-spec.md#1-explore--localeexplore-public).

> **Current implementation:** the API is built: `GET /api/v1/explore/brands`, `GET /api/v1/explore/brands/{id}`, `GET /api/v1/paints` (the filters below), `GET /api/v1/paints/{id}`, with a server cache and `ETag`/`Cache-Control` ([caching-strategy.md](../architecture/caching-strategy.md)). The Favorites and Existences lists take the same filters. The web screens are not built.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant Cache as Server cache
    participant DB as SQL Server

    User->>App: Opens Explore
    App->>API: GET /api/v1/explore/brands
    API->>Cache: explore:brands
    alt Cached
        Cache-->>API: Brands with counts
    else Not cached
        API->>DB: EXEC sp_ListExploreBrands
        API->>Cache: Keep it (5 minutes)
    end
    API-->>App: Brand tiles (ETag, max-age 60)

    User->>App: Taps Vallejo
    App->>API: GET /api/v1/explore/brands/{id}
    API->>Cache: explore:brand:{id}
    API->>DB: EXEC sp_ListExploreCategories (only on a miss)
    API-->>App: Brand + categories with counts and preview colors

    User->>App: Taps Model Color
    App->>API: GET /api/v1/paints?brandId=…&category=Model Color&skip=0&take=20
    API->>Cache: paints:list:… (everyone shares this page)
    API->>DB: EXEC sp_ListPaints (only on a miss)
    opt Signed in
        API->>DB: EXEC sp_GetPaintFlags (this page's ids)
        Note over API: Marks isFavorite and inExistences on a copy; the cached page is untouched
    end
    API-->>App: { items, total }

    User->>App: Picks the Blue chip, types "dark"
    App->>API: GET /api/v1/paints?…&colorFamily=Blue&q=dark
    API-->>App: { items, total } (the previous rows stay on screen until it arrives)

    User->>App: Taps a paint
    App->>API: GET /api/v1/paints/{id}
    API->>DB: EXEC sp_GetPaintById
    alt Paint exists
        API->>DB: EXEC sp_FindEquivalentPaints (other brands, take 3)
        DB-->>API: Up to 3 equivalents
        API-->>App: PaintDetailDto (with topEquivalencies)
        App->>User: Detail panel
    else Removed or unknown
        API-->>App: 404
    end
```

## The three levels

| Level | Route | API | What the tile or row shows |
|---|---|---|---|
| Brands | `/explore` | `GET /explore/brands` | name or logo, paint count, category count. A brand with no paints yet is listed dimmed. |
| Categories | `/explore/{brandSlug}` | `GET /explore/brands/{id}` | an "All {brand} paints" tile, then each category: name, paint count, up to five preview swatches. |
| Paints | `/explore/paints?brandId=&category=&…` | `GET /paints` | swatch, name, "brand · category · code", finish and Discontinued tags, favorite and Existences toggles. |

A brand's paints with no category are reached through the "All {brand} paints" tile; they are counted in the brand's total but have no category tile. Brand and category are ordinary filters of the paint list, so "all Vallejo paints", "every Inks across brands" and a global search by code are the same request with different parameters.

## Filters

All combine, all are optional, and blank means off. They are the same for Explore, Favorites and Existences, defined once in the database (`fn_FilteredPaints`, see [schema.md](../database/schema.md#explore-one-filter-function-three-lists)).

| Filter | Parameter | Notes |
|---|---|---|
| Search | `q` | Part of a name or of a brand code, ignoring case. `70.951`, `70951` and `70 951` find the same paint. Up to 64 characters. No typo tolerance yet ([search-strategy.md](../architecture/search-strategy.md)). |
| Color family | `colorFamily` | Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black. Worked out from the paint's color, so every paint has one; a guide, not exact ([schema.md](../database/schema.md#color-family-a-computed-guide-for-the-explore-filter)). |
| Brand, category | `brandId` (or `brand` by name), `category` | Category only means something with a brand: two brands can both have a "Base". |
| Finish | `finish` | Matt, gloss, metallic and so on, exact, ignoring case. |
| Availability | `discontinued` | `false` = only paints still sold, `true` = only discontinued, left out = both. |
| In my Existences | `owned` | Signed in only. `true` = paints I own, `false` = the ones I do not. |
| Favorites | `favorite` | Signed in only. `true` = my favorites, `false` = the others. |
| Sort | `sort` | `default` (brand, the brand's own order, code, name), `name`, `code`, `color` (rainbow, light to dark). |
| Paging | `skip`, `take` | `take` 1 to 100, 20 by default. The response carries the `total` that pass the filters, so the app knows when "load more" ends. |

These are the filters chosen as the most useful for a painter standing at a shelf or planning a purchase: find by what is printed on the pot (search, code), by what the paint looks like (color family, finish), and by what they already have (owned, favorites, available). Brand and category are the navigation itself. What was left out on purpose: release year (nobody shops by it), price and stock (not in the catalog), and a multi-select color family (one chip at a time keeps the list obvious; if painters ask for "greens and blues", `colorFamily` can take a list later without breaking `v1`).

An invalid filter (a color family that is not on the list, an unknown `sort`, `take` outside 1 to 100, text over 64 characters) is a `400`. `owned` or `favorite` without a token is a `401`.

## Speed

- **The server keeps what everyone shares.** Brands, a brand's categories and each filtered page are cached in memory for 5 minutes, cleared at once when an Admin creates or edits a paint through the API. A catalog import (a different process) shows up when the entries expire. The user's marks are added on top for each request, so the shared page is never per-user.
- **The browser and a CDN keep it too.** Anonymous responses carry `ETag` and `Cache-Control: public, max-age=60, stale-while-revalidate=300`. A revalidation with `If-None-Match` is a `304` with no body. Signed-in `/paints` responses are `private` and revalidated each time.
- **The database does the paging.** `OFFSET`/`FETCH` plus a total, with `idx_brand_category` behind the Explore path ([schema.md](../database/schema.md#pagination-implemented-at-the-database-level-the-api-is-a-thin-passthrough)). Measured on 30,000 paints: uncached 44 to 126 ms, cached 0.1 to 0.5 ms (details and caveats in [caching-strategy.md](../architecture/caching-strategy.md#measured)).
- **The app avoids waiting.** TanStack Query `staleTime` 60 s, `keepPreviousData` while filters change, infinite "load more" instead of numbered pages, and a brand's categories prefetched when its tile is hovered or visible.

## Rules

- Removed paints and paints of removed brands never appear. Discontinued paints do, with a tag, unless `discontinued=false`.
- The counts on a brand tile and a category tile are the active paints, and follow an edit within the cache time (immediately for an edit through the API).
- "Similar in other brands" is worked out when the detail opens, like [camera match](camera-color-match.md) but starting from the paint's own color, and showing the 3 closest from other brands. If the first is a `PoorMatch`, the app shows a "no close match" note. The section is hidden only when no other brand has paints.
- Signed-in users can [favorite a paint](favorites.md) or [add it to Existences](scan-to-existences.md#managing-the-list) from the row or from the detail panel; the toggles update the cached page in place.
- The paint form's category suggestions come from `GET /api/v1/brands/{id}/categories` (names only), not from the Explore tiles.
