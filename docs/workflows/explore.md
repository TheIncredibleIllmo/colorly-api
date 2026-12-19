# Workflow: Explore the Catalog

The public landing page and the way into the catalog (`/[locale]/explore`). Three levels, each one tap from the last: **brands**, then a brand's **categories** (its ranges: Vallejo's Model Color, Game Color, Xpress Color and Inks; Citadel's Base, Layer and Shade), then the **paints** of one category, as a filterable list like the Existences list. Opening a paint shows its detail and its closest paints in other brands. No sign-in needed; signed-in users also see which paints they favorited or own. Screen details: [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#1-explore--localeexplore-public).

> **Current implementation:** the API is built: `GET /api/v1/explore/brands`, `GET /api/v1/explore/brands/{id}`, `GET /api/v1/paints` (the filters below), `GET /api/v1/paints/{id}`, with `ETag`/`Cache-Control` and a small server cache for browse pages ([caching-strategy.md](../architecture/caching-strategy.md)). The Favorites and Existences lists take the same filters. The web screens are built in `colorly-web` (`src/features/paints/`), signed out only: the favorite and Existences toggles and the Mine and Favorites filters come with sign-in, the finish filter waits for catalog data that has finishes (the Vallejo charts have none), and on a phone the filters wrap instead of folding into a `Sidebar`.

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant Cache as Server cache (browse pages only)
    participant DB as SQL Server

    User->>App: Opens Explore
    App->>API: GET /api/v1/explore/brands
    API->>DB: EXEC sp_ListExploreBrands
    API-->>App: Brand tiles (ETag, max-age 60: the browser reuses them)

    User->>App: Taps Vallejo
    App->>API: GET /api/v1/explore/brands/{id}
    API->>DB: EXEC sp_ListExploreCategories
    API-->>App: Brand + categories with counts and preview colors (404 if no such brand)

    User->>App: Taps Model Color
    App->>API: GET /api/v1/paints?brandId=…&category=Model Color&skip=0&take=20
    API->>Cache: paints:list:… (a browse page: everyone shares it)
    API->>DB: EXEC sp_ListPaints (on a miss, or for any page not kept: text search, other page sizes, personal filters)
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
        DB-->>API: Up to 5 equivalents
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
| Search | `q` | Words from a paint's name (English or Spanish), brand or code, ignoring case; typos in names are tolerated (`Leadbelchr`). `70.951`, `70951` and `70 951` find the same paint, and a code tolerates no typo. The best match comes first unless another sort is chosen. If the search engine is off or finds nothing, part of a name or code matches instead (`belcher` finds Leadbelcher). Up to 64 characters ([search-strategy.md](../architecture/search-strategy.md)). |
| Color family | `colorFamily` | Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black. Worked out from the paint's color, so every paint with a color has one; a guide, not exact. `None` finds the paints with no color at all (a varnish, a medium, a thinner), which no family contains ([schema.md](../database/schema.md#color-family-a-computed-guide-for-the-explore-filter)). |
| Brand, category | `brandId` (or `brand` by name), `category` | Category only means something with a brand: two brands can both have a "Base". |
| Finish | `finish` | Matt, gloss, metallic and so on, exact, ignoring case. |
| Availability | `discontinued` | `false` = only paints still sold, `true` = only discontinued, left out = both. |
| In my Existences | `owned` | Signed in only. `true` = paints I own, `false` = the ones I do not. |
| Favorites | `favorite` | Signed in only. `true` = my favorites, `false` = the others. |
| Sort | `sort` | `default` (brand, the brand's own order, code, name), `name`, `code`, `color` (rainbow, light to dark), `newest` (the paint added to the catalog last first; the paint list items carry `createdAt`, which the Admin Paints tab shows). |
| Paging | `skip`, `take` | `take` 1 to 100, 20 by default. The response carries the `total` that pass the filters, so the app knows when "load more" ends. |

These are the filters chosen as the most useful for a painter standing at a shelf or planning a purchase: find by what is printed on the pot (search, code), by what the paint looks like (color family, finish), and by what they already have (owned, favorites, available). Brand and category are the navigation itself. What was left out on purpose: release year (nobody shops by it), price and stock (not in the catalog), and a multi-select color family (one chip at a time keeps the list obvious; if painters ask for "greens and blues", `colorFamily` can take a list later without breaking `v1`).

An invalid filter (a color family that is not on the list, an unknown `sort`, `take` outside 1 to 100, text over 64 characters) is a `400`. `owned` or `favorite` without a token is a `401`.

## Speed

- **The browser is the main cache.** The three catalog reads are the same for everyone and change rarely, so they carry `ETag` and `Cache-Control: public, max-age=60, stale-while-revalidate=300`: most repeat visits never reach the server, and a revalidation with `If-None-Match` is a `304` with no body. Signed-in `/paints` responses are `private` and revalidated each time (the body has that user's marks).
- **The server keeps only browse pages.** A page of `/paints` with no free-text `q`, the app's page size (20), an aligned `skip` and at least one paint is kept in memory for 5 minutes and cleared at once when an Admin creates or edits a paint through the API (a catalog import, a different process, shows up at expiry). Brands and a brand's categories are not kept: they cost about 2 ms. The user's marks are added to a copy on every request, so the shared page is never per-user.
- **The database does the paging, from one read of each paint.** `OFFSET`/`FETCH` plus a total, with `idx_brand_category` behind the Explore path ([schema.md](../database/schema.md#pagination-implemented-at-the-database-level-the-api-is-a-thin-passthrough)). Uncached and warm, at 3,000 paints: 3 to 10 ms for a filtered page, about 18 ms for the unfiltered list; the user's own lists 5 to 10 ms ([schema.md](../database/schema.md#explore-one-filter-function-three-lists) has the table and the caveats).
- **The app avoids waiting.** TanStack Query `staleTime` 60 s, `keepPreviousData` while filters change, infinite "load more" instead of numbered pages, and a brand's categories prefetched when its tile is hovered or visible.

## Rules

- Removed paints and paints of removed brands never appear. Discontinued paints do, with a tag, unless `discontinued=false`.
- The counts on a brand tile and a category tile are the active paints, and follow an edit within a minute (how long a browser may reuse the response).
- "Similar in other brands" is worked out when the detail opens, like [camera match](camera-color-match.md) but starting from the paint's own color, and showing the 3 closest from other brands. If the first is a `PoorMatch`, the app shows a "no close match" note. The section is hidden only when no other brand has paints.
- Signed-in users can [favorite a paint](favorites.md) or [add it to Existences](scan-to-existences.md#managing-the-list) from the row or from the detail panel; the toggles update the cached page in place.
- The paint form's category suggestions come from `GET /api/v1/brands/{id}/categories` (names only), not from the Explore tiles.
