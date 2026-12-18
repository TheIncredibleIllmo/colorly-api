# Folder Structure

Expands [general/fe-simple-folder.md](../general/fe-simple-folder.md) — the five-folder sketch (`app/`, `components/`, `features/`, `lib/`, `utils/`) is the right shape and stays unchanged at the top level. This doc fills it in with this project's actual feature domains and reconciles it against decisions already made elsewhere (locale-prefixed routing, where `messages/` lives, SignalR client placement) so there's one place a new contributor reads instead of piecing it together from five docs.

The tree below was already rooted at `colorly-web/` as its own top-level project, which turned out to anticipate [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)'s later decision to split frontend and backend into two separate GitHub repos — nothing here needed to change for that split.

## Full tree

> **Separate folder, separate repo.** The application structure must be handled as two separate folders backed by two separate GitHub repos, not a monorepo. This frontend tree lives in its own folder and its own repo, **`colorly-web`**. The backend lives in **`colorly-api`**, with its own folder and its own repo (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md#folder-structure)). Nothing in the frontend tree may reference backend files by relative path, and the reverse also holds. The two communicate only through the HTTP API contract ([../api/api-contract.md](../api/api-contract.md)). See [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo) for the full rationale.

```
colorly-web/
├── public/                          # Static assets — icons, PWA manifest (see mobile-pwa-strategy.md)
├── components.json                  # shadcn/ui CLI settings (base-nova style, Base UI, Lucide, aliases)
├── postcss.config.mjs               # Tailwind CSS v4 as a PostCSS plugin
├── messages/                        # next-intl translation files — see i18n/localization-strategy.md
│   ├── en.json
│   └── es.json
├── src/
│   ├── app/                         # STRICTLY routing, layouts, page shells — no business logic
│   │   ├── [locale]/                # next-intl URL-prefixed locale routing (/en/..., /es/...)
│   │   │   ├── (public)/            # route group: no auth required
│   │   │   │   ├── page.tsx         # redirects to explore/
│   │   │   │   ├── explore/         # brands (page.tsx), [brandSlug]/ (categories), paints/ (the list, filters in the query string) — see workflows/explore.md
│   │   │   │   └── match/           # camera color-match page
│   │   │   ├── (authenticated)/     # route group: requires session — see auth/authentication-strategy.md
│   │   │   │   ├── recipes/         # every recipe is private to its owner (pendings #49)
│   │   │   │   │   ├── page.tsx     # My Recipes list
│   │   │   │   │   ├── new/
│   │   │   │   │   └── [id]/page.tsx  # owner-only detail (+ [id]/edit/)
│   │   │   │   ├── existences/      # owned paints (page.tsx) + scan/ (phone-only scanner) — see architecture/existences.md
│   │   │   │   ├── favorites/       # favorite paints
│   │   │   │   ├── account/         # account settings — see mvp-mockup-spec.md screen 7
│   │   │   │   └── admin/           # Admin-role-only — see auth/authentication-strategy.md#role-capabilities
│   │   │   └── layout.tsx
│   │   ├── layout.tsx               # RootLayout — prefetches feature flags, loads Geist, runs the dark-mode boot script, mounts the Toaster — see feature-flags-consumption.md, ui-styling-strategy.md#theming-lightdark-mode-mvp-requirement
│   │   └── globals.css              # Tailwind, the shadcn theme: the design tokens as CSS variables, light and .dark
│   │
│   ├── components/                  # GLOBAL, feature-agnostic UI only
│   │   ├── ui/                      # shadcn/ui components (Button, Card, Dialog, Select, …), added with
│   │   │                            # `npx shadcn@latest add`; ours to edit — see ui-styling-strategy.md
│   │   ├── app-header.tsx           # the top bar: logo, nav (+ Admin link for the Admin role), theme toggle, locale switch, avatar menu
│   │   ├── theme.ts                 # the dark-mode boot script and applyTheme()
│   │   ├── theme-toggle.tsx         # nav sun/moon toggle: flips the .dark class on <html>
│   │   ├── locale-switcher.tsx      # EN | ES ToggleGroup
│   │   ├── providers.tsx            # QueryClientProvider
│   │   └── avatar-menu.tsx          # the header avatar DropdownMenu; its Admin item, like the top-bar Admin link, shows only for the Admin role
│   │
│   ├── features/                    # PRODUCT DOMAINS — one folder per bounded concern
│   │   ├── paints/                  # the catalog: Explore and the paint list shared with Favorites and Existences
│   │   │   ├── api/                 # TanStack Query hooks — see state-management-strategy.md
│   │   │   │   ├── useExploreBrands.ts          # GET /explore/brands
│   │   │   │   ├── useExploreBrand.ts           # GET /explore/brands/{id}
│   │   │   │   ├── useSearchPaints.ts           # GET /paints, infinite query, keepPreviousData
│   │   │   │   └── useSearchPaints.test.ts
│   │   │   ├── components/
│   │   │   │   ├── BrandsView.tsx, BrandCategoriesView.tsx, PaintListView.tsx   # Explore's three levels
│   │   │   │   ├── BrandTile.tsx                # + BrandTile.test.tsx
│   │   │   │   ├── CategoryTile.tsx
│   │   │   │   ├── PaintRow.tsx                 # the row Explore, Favorites and Existences all show (+ test)
│   │   │   │   ├── PaintFilterBar.tsx           # color chips, availability, brand, category, sort; state in the URL (+ test)
│   │   │   │   ├── PaintDetailDialog.tsx        # bottles, barcodes, similar paints in other brands
│   │   │   │   ├── SearchField.tsx, Swatch.tsx, LoadError.tsx
│   │   │   └── types.ts
│   │   ├── camera/                              # shared by camera-match and inventory (2 features → promoted, per the rule below)
│   │   │   ├── hooks/useRearCamera.ts           # getUserMedia (rear camera), permission state, stop on unmount
│   │   │   ├── lib/isPhoneClass.ts              # the phone-only gate used by Match and the scanner
│   │   │   └── components/CameraGuideOverlay.tsx
│   │   ├── inventory/                           # Existences (UI name) — see architecture/existences.md
│   │   │   ├── api/
│   │   │   │   ├── useInventory.ts              # GET list (paged)
│   │   │   │   └── useToggleInventory.ts        # PUT/DELETE, optimistic (+ Undo)
│   │   │   └── components/
│   │   │       ├── ScanPanel.tsx                # top of the list: opens the scanner (desktop: QR + manual entry)
│   │   │       └── ExistenceRow.tsx             # swatch, name, brand · category · brand code, favorite + remove icons
│   │   ├── scanner/                             # identify a pot — shared by inventory (Existences) and camera-match (Scan pot mode)
│   │   │   ├── api/
│   │   │   │   ├── useLookupPaint.ts            # GET /paints/lookup (barcode or brand + code)
│   │   │   │   └── useIdentifyPaint.ts          # POST /paints/identify (one photo, OCR)
│   │   │   ├── components/
│   │   │   │   ├── PaintScanner.tsx             # live barcode decoding, Read code, Type it
│   │   │   │   ├── ScanResultCard.tsx
│   │   │   │   └── ManualPaintEntry.tsx         # brand Dropdown + code (iPhone: Scan Text hint), or search by name
│   │   │   ├── lib/barcodeDecoder.ts            # native BarcodeDetector or the barcode-detector ponyfill (lazy-loaded .wasm)
│   │   │   └── schemas/manualCodeSchema.ts      # Zod
│   │   ├── camera-match/
│   │   │   ├── api/useMatchColor.ts
│   │   │   ├── components/CameraCapture.tsx
│   │   │   ├── lib/extractColor.ts                # Canvas sampling — see camera-color-extraction.md
│   │   │   ├── lib/calibration.ts                 # white-reference gains (linear light)
│   │   │   ├── store/useCameraMatchStore.ts       # Zustand — mode, capture step, calibration
│   │   │   └── store/useCameraMatchStore.test.ts
│   │   ├── recipes/
│   │   │   ├── api/
│   │   │   │   ├── useCreateRecipe.ts
│   │   │   │   ├── useMyRecipes.ts
│   │   │   │   └── useConvertRecipe.ts
│   │   │   ├── hooks/useConversionListener.ts    # SignalR RecipeConversionCompleted — see realtime-signalr.md
│   │   │   ├── components/
│   │   │   │   ├── CreateRecipeForm.tsx
│   │   │   │   └── RecipeIngredientList.tsx
│   │   │   ├── schemas/
│   │   │   │   ├── createRecipeSchema.ts          # Zod — see validation-strategy.md
│   │   │   │   └── createRecipeSchema.test.ts
│   │   │   └── types.ts
│   │   ├── favorites/                             # favorite PAINTS — see state-management-strategy.md
│   │   │   └── api/
│   │   │       ├── useFavoritePaints.ts             # GET list; also the source of which hearts are filled
│   │   │       └── useToggleFavoritePaint.ts        # PUT/DELETE, optimistic
│   │   ├── admin/                                 # Admin-only slices — mirrors backend Features/Admin/ and the brand routes
│   │   │   ├── api/useSearchUsers.ts
│   │   │   ├── api/useAssignRole.ts
│   │   │   ├── api/useSuspendUser.ts, useRestoreUser.ts
│   │   │   ├── api/useAdminBrands.ts               # POST/PUT /admin/brands, PUT /admin/brands/{id}/logo
│   │   │   ├── api/useCatalogImport.ts             # POST /admin/paints/imports, then polls GET /admin/paints/imports/{id}
│   │   │   ├── components/AdminTabs.tsx            # Paints | Brands | Users | Import
│   │   │   ├── components/UserTable.tsx
│   │   │   ├── components/BrandTable.tsx, BrandDialog.tsx
│   │   │   ├── components/CatalogImportPanel.tsx
│   │   │   └── components/PaintFormDialog.tsx      # with the Bottles list and the barcode confirmation checkbox
│   │   └── feature-flags/                         # cross-cutting infrastructure, not a product domain — see feature-flags-consumption.md
│   │       ├── api/useFeatureFlags.ts
│   │       └── components/FeatureGate.tsx
│   │
│   ├── lib/                         # Third-party SDK initializations — one file, one SDK
│   │   ├── api-client.ts            # Axios instance — see state-management-strategy.md
│   │   ├── api-types.ts             # generated by openapi-typescript — see api/openapi-tooling.md
│   │   ├── query-client.ts          # TanStack Query client
│   │   ├── signalr.ts               # @microsoft/signalr hub connection — see realtime-signalr.md
│   │   └── auth.ts                  # next-auth config (Entra External ID) + refresh-token logic — see token-refresh-strategy.md
│   │
│   ├── utils/                       # Global standalone helper functions — no side effects, no SDKs
│   │   ├── color.ts                 # RGB↔hex formatting for display (NOT the RGB→LAB→ΔE math — that's server-side only, see database/schema.md)
│   │   └── format.ts                # date/number formatting helpers
│   │
│   └── middleware.ts                # next-intl locale routing + auth route protection, composed
│
├── vitest.config.ts                 # see unit-testing-strategy.md
├── vitest.setup.ts
├── e2e/                             # Playwright — see testing/testing-strategy.md (lives outside src/, not part of the app bundle)
├── next.config.ts
├── .env.example                     # see "Environment variables" below
└── package.json
```

## Environment variables

```bash
# .env.example — checked in; .env.local (actual values) is gitignored
NEXT_PUBLIC_API_URL=          # the api repo's base URL — see devops/dev-environment-standards.md for the two-repo split

# Server-only — never NEXT_PUBLIC_, read exclusively inside lib/auth.ts's server-side callbacks.
# See token-refresh-strategy.md for how each is used.
ENTRA_CLIENT_ID=
ENTRA_CLIENT_SECRET=
ENTRA_TENANT_ID=
NEXTAUTH_SECRET=
NEXTAUTH_URL=
```

One client-exposed variable, plus five server-only ones added alongside the token-refresh implementation (see [token-refresh-strategy.md](token-refresh-strategy.md)). `NEXT_PUBLIC_` prefix on the first because it's read client-side (every `apiClient`/TanStack Query call needs it, see [state-management-strategy.md](state-management-strategy.md)), which means it's bundled into the client JS and is **not** a place for anything secret. The five auth variables are the opposite case on purpose — `next-auth`'s server-side session handling is exactly what keeps a client secret and a refresh token out of bundled JS, so those five are read only in `lib/auth.ts`'s callbacks (which run server-side, even though the file lives in the same repo) and must never gain a `NEXT_PUBLIC_` prefix by copy-paste habit. Per-environment values (local Aspire URL, `dev`/`prod` API URLs, and each of the five auth variables) are set per environment without being committed: `NEXT_PUBLIC_API_URL` and the build version (`NEXT_PUBLIC_APP_VERSION`, `NEXT_PUBLIC_GIT_SHA`, see [../devops/versioning.md](../devops/versioning.md)) are baked in at build time by the web pipeline, and the five server-only auth variables are App Service app settings (Key Vault references) set by Terraform — see [ci-cd-strategy.md](../devops/ci-cd-strategy.md)'s Secrets section and [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md).

## Loading states

Next.js App Router's `loading.tsx` file convention per route segment, paired with shadcn/ui's `Skeleton` component — not a hand-rolled spinner:

```typescript
// app/[locale]/(public)/recipes/[id]/loading.tsx
import { Skeleton } from '@/components/ui/skeleton';

export default function RecipeDetailLoading() {
  return <Skeleton className="h-64 w-full rounded-xl" />;
}
```

The `Skeleton` is sized with Tailwind classes, shaped roughly like the real content (here a full-width card).

Next.js renders this automatically while the route segment's server-side data fetch is in flight — no manual `isLoading` check needed at the page level. Inside a client component driven by TanStack Query instead (e.g. paint search results updating as the user types), the equivalent is the query's own `isPending`, rendering a `Skeleton` in place of the result list — same primitive, different trigger, since a `loading.tsx` only covers the initial route-level fetch, not every subsequent client-side query.

## Rules per folder

- **`app/`** — routing only. A page component reads params/searchParams, maybe does a server-side fetch for non-interactive content, and renders components from `features/`. If a `page.tsx` has real business logic in it, that logic is in the wrong file.
- **`components/`** — global and feature-agnostic *only*. `components/ui/` holds the shadcn/ui components (generated, then ours to edit); the rest of the folder holds only the hand-authored, genuinely app-wide compositions built on them — `app-header.tsx`, `theme-toggle.tsx`, `locale-switcher.tsx`, `avatar-menu.tsx`. Same rule the backend applies to `Common/`: something moves here only once 2+ features genuinely need the identical component, never pre-emptively — see ["What's genuinely shared" in backend-architecture.md](../architecture/backend-architecture.md#whats-genuinely-shared-common-vs-what-looks-shared-but-isnt).
- **`features/{domain}/`** — one folder per product domain, each self-contained: its own `api/` (TanStack Query hooks), `components/`, `schemas/` (Zod, where forms exist), and `store/` (Zustand, only where genuine client-only state exists — not every feature needs one; `paints/` and `favorites/` above don't). This is the same vertical-slice idea as the backend's `Features/{Area}/`, deliberately — a developer working on `recipes/` shouldn't need to open `favorites/` or `admin/` to finish a change. Feature folders here roughly mirror the backend's slices (`paints`, `recipes`, `admin`) but aren't required to match 1:1 — `camera-match` and `favorites` are frontend-only groupings because they're distinct enough UI concerns even though both call into the backend's `Paints` slices.
- **`lib/`** — one file per third-party SDK, initialization only (client construction, interceptors, config). Not a dumping ground for logic — a hook that *uses* `lib/signalr.ts` belongs in the relevant feature's `api/` folder, not in `lib/` itself.
- **`utils/`** — pure functions, no SDK imports, no side effects. If it needs to import something from `lib/`, it's not a utility, it belongs in a feature.

## Why `api/`, not `hooks/`, inside each feature

The simple-folder sketch says "Actions, components, hooks, types" generically. This project names the hooks folder `api/` specifically, not `hooks/`, because every hook in there is a TanStack Query wrapper around an HTTP call — `useSearchPaints`, `useCreateRecipe`. A feature-local, non-network hook (rare, but e.g. a small derived-state hook) stays inline in the component file that uses it rather than getting its own folder, per the same "don't build the abstraction before two things need it" rule. If a feature ever needs a genuine non-network shared hook, `hooks/` gets added to that feature at that point — not created empty in advance.

## No top-level `hooks/` folder

Deliberately omitted from the tree, unlike some Next.js starters. A hook shared across 2+ features is exactly the "looks shared, isn't (yet)" trap called out above — it goes in the specific feature that needs it first, and only gets promoted to a genuinely global location if a second, unrelated feature needs the identical logic. Nothing in this project's MVP scope needs that yet.

## Tests are co-located, not in a parallel tree

`PaintCard.tsx` and `PaintCard.test.tsx` sit next to each other, same folder — not mirrored into a separate `__tests__/` tree the way the original MVP doc's example showed. This is the opposite convention from the *backend*, where `Colorly.Api.Tests/Features/...` mirrors `Features/...` in a **separate project** (because C# test projects have to be separate compilation units). TypeScript/Vitest has no such constraint, so co-location wins here — one fewer path to keep in sync when a file moves. Full rationale and examples: [unit-testing-strategy.md](unit-testing-strategy.md).

## No `app/api/` BFF layer

Every feature — including feature flags — calls the .NET backend directly through `lib/api-client.ts`, the same Axios instance TanStack Query wraps everywhere else (see [state-management-strategy.md](state-management-strategy.md) and [feature-flags-consumption.md](feature-flags-consumption.md)). An earlier draft of the feature-flags doc sketched a Next.js Route Handler proxying `/api/feature-flags`, reasoning the browser "shouldn't have a direct path to Azure App Configuration" — but the .NET backend's own endpoint already *is* that boundary (it returns evaluated booleans, never a connection string), so a Next.js proxy in front of it would just be an extra hop protecting against nothing. If a genuine BFF need shows up later (aggregating multiple backend calls into one response, for example), it goes in `app/api/` at that point — not scaffolded in advance for a problem that doesn't exist yet.
