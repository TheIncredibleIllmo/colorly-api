# MVP Mockup / Wireframe Spec

This doc exists because there's no live Figma connection in this environment (no MCP server configured — see [claude-code-setup.md](../claude-code/claude-code-setup.md) if that gets added later) — so instead of Claude drawing frames directly, this is the handoff artifact: every MVP screen, its purpose, its states, and the exact components it's built from, cross-referenced to the real folder/component names in [folder-structure.md](folder-structure.md) so a designer (or Claude, once Figma MCP is wired up and reading an actual file) can build faithful mockups without re-deriving the app's structure from scratch. Low-fidelity ASCII layout, not pixel-precise — the goal is unambiguous structure and content, not visual polish.

Scope: **Phase 1 (Weeks 1-4) + the auth/account shell** from [colorly_mvp.md](../general/colorly_mvp.md) — paint browse, camera color-match, your own recipes, Existences (your paint stock, filled by scanning pots — screens 11 and 12), favorite paints, auth. Phase 2 stretch items (brand conversion) are included but marked **(Phase 2)** so a designer knows what's core vs. stretch. **There are no community or social screens** (pendings #49): no comments, no notifications, no public recipe browse, no sharing. Recipes are private to their owner, and Favorites holds paints.

Visual direction: **clean and minimalistic, strictly within shadcn/ui's components and Colorly's design tokens** — see [Enforcement rules](#enforcement-rules) below before mocking anything. This isn't a loose stylistic preference; it's a constraint. A mockup that introduces its own colors, spacing, icons, or component shapes outside that system produces something the frontend can't actually build faithfully — restraint here is what keeps the eventual Figma-to-code handoff (via Dev Mode MCP or manual translation) accurate instead of aspirational.

> **Library history**: this doc first specified shadcn/ui + Tailwind CSS, then PrimeReact v9 + PrimeFlex + PrimeIcons, and since 2026-12-18 **shadcn/ui on Base UI + Tailwind CSS v4 + Lucide** again — see [ui-styling-strategy.md](ui-styling-strategy.md) for why. Every screen and rule below reflects the current stack, and the Figma file was restyled to match (see [Figma handoff structure](#figma-handoff-structure-recommended)).

## How to use this doc

1. **Design system first** (below), so every screen mockup pulls from the same component set instead of one-off invented UI.
2. **One Figma frame per screen**, named after its route (e.g. `recipes/[id]`) — makes the mapping back to `app/[locale]/...` unambiguous when it's time to build.
3. **Mobile frame first, desktop second**, per screen — this app's signature feature (camera color-match) is phone-first, and [mobile-pwa-strategy.md](mobile-pwa-strategy.md) already commits to a responsive PWA, not a desktop-primary design.
4. **Light frame first, dark second**, per screen — see [Theming](#theming-lightdark-mode) below; both are shipped, neither is optional, and dark mode is a mode swap of the same tokens, not a separate design pass.
5. Every component named in a wireframe below (`PaintRow`, `RecipeIngredientList`, `Skeleton`, ...) is a real name from [folder-structure.md](folder-structure.md) or a shadcn/ui component from [ui-styling-strategy.md](ui-styling-strategy.md) — reuse the name in Figma layer/component naming so Dev Mode annotations line up with actual code later.

---

## Design system

The app's look is shadcn/ui's `base-nova` style with Colorly's design tokens, exactly as configured in [ui-styling-strategy.md](ui-styling-strategy.md). **Nothing below is a suggestion to riff on.** A mockup that introduces a custom color, a custom spacing value, a non-Lucide icon, or a component shape shadcn/ui doesn't have is not a valid MVP mockup, however good it looks in isolation — the frontend would have to build it from scratch or quietly ignore it. If a screen genuinely needs something outside this list, that's a design-system gap to flag and resolve in [ui-styling-strategy.md](ui-styling-strategy.md) first, not a one-off to draw and hope gets built as-is.

### Enforcement rules

- **Components**: shadcn/ui components only, used with their default anatomy (don't redraw a `Dialog` with a custom close-button position, don't invent a `Card` with different padding than the component has). The [component inventory](#component-inventory-shadcnui-components-this-mvp-needs) below is the full list — nothing outside it.
- **Styling surface**: Tailwind utilities and the design tokens only — no hand-picked hex colors, no arbitrary one-off CSS. **One narrow, explicit exception**: paint swatches render a specific paint's actual `HexCode` — that's real per-record data, not a design choice, so an inline `style={{ backgroundColor: hex }}` on the swatch element specifically is correct and expected, not a violation of this rule.
- **Color**: the **Design Tokens** (Light and Dark, see [ui-styling-strategy.md](ui-styling-strategy.md#theme-the-design-tokens)): neutral surfaces with **indigo** (`primary`) as the **one** accent for primary actions (search, capture, save, favorite-filled). No second accent, no gradient, no decorative color. Status color comes only from a component variant (`Button variant="destructive"`, `Badge variant="info" | "success" | "warning" | "destructive"`), never a hand-picked shade.
- **Typography**: **Geist**, one family. Hierarchy comes from Tailwind's size/weight utilities (`text-sm`/`text-base`/`text-lg`/`text-2xl`, `font-medium`/`font-semibold`) and `text-muted-foreground`, not from a second typeface.
- **Corner radius & elevation**: the theme's radius (`--radius`, 10px): `rounded-lg` on buttons and inputs, `rounded-xl` on cards and dialogs, pills on badges. Cards and dialogs have a hairline ring, not a shadow; only menus and popovers get `shadow-md`. No custom radius or shadow on one screen.
- **Spacing**: Tailwind's 4px scale (`p-2` = 8px, `gap-3` = 12px, `p-4` = 16px) — snap every gap, padding and margin in Figma to a step of 4. Vertical stacking is `flex flex-col gap-{n}` on the container.
- **Icons**: **Lucide** exclusively (`lucide-react`, e.g. `<SearchIcon />`) — see the [icon mapping](#icon-mapping) below for exactly which icon stands in for which wireframe placeholder. No emoji, no other icon library, anywhere in the actual UI (the emoji used in the ASCII wireframes throughout this doc are placeholders for *this document's* readability only — never render an emoji as UI chrome).
- **Motion**: the components' own enter/exit animations (`Dialog`, `Sheet`, `DropdownMenu`, `Select`, through `tw-animate-css`), plus Motion — already a dependency via NextStep, see [onboarding-strategy.md](onboarding-strategy.md) — for the tour specifically. Don't add a second animation library for a hover effect or a page transition.
- **One primary action per screen**: exactly one `Button` per screen uses the `default` variant (Explore's search, Match's capture button, Create Recipe's save button); every other action uses `outline`, `secondary` or `ghost`, so nothing competes with it for attention. This is the main mechanism for the "clean, minimalistic" goal — restraint on emphasis, not fewer features.

### Breakpoints

Tailwind defaults: `sm` 640px, `md` 768px, `lg` 1024px, `xl` 1280px. Mobile-first: design the phone frame (375–390px wide) as the source of truth per screen, then adapt up — never the reverse.

### Icon mapping

The ASCII wireframes in this doc use emoji as compact placeholders (for this document's own readability in plain text). Each one maps to exactly one **Lucide** icon — use the mapped icon, not a similar-looking alternative, so every mockup and the eventual build render the same glyph. In Figma the icons are components named `lucide/<name>`.

| Wireframe placeholder | Meaning | Lucide icon |
|---|---|---|
| 🧭 | Explore nav | `compass` |
| 🔍 | Search | `search` |
| 📷 | Camera / Match nav | `camera` |
| 📋 | Recipes nav | `book-open` |
| 👤 | Account / avatar fallback | `user` |
| ♥ | Favorite paint (toggle on a paint row or paint detail, and the Favorites nav tab) | `heart` (outline default, filled with `fill-current` when active) |
| 🔄 | Convert brand | `refresh-cw` |
| 🚫 | Discontinue / suspend | `ban` |
| 🗑 | Delete / remove from Existences | `trash-2` |
| 📦 | Existences nav (owned paints) | `package` |
| ▥ | Scan a barcode / open the scanner | `barcode` |
| ✕ | Remove row / close | `x` |
| 🛡 | Admin (top bar link, phone header button, avatar menu) | `shield` |
| ⚪ | Camera capture shutter | not an icon — a plain circular `Button` (see screen 2) |
| 🌙 / ☀️ | Theme toggle | `moon` / `sun` (swap based on active theme — see [Theming](#theming-lightdark-mode)) |

Icon sizing: Lucide icons are SVGs sized with `size-*`: `size-4` (16px) inline with text and inside buttons (the `Button` sizes them for you), `size-5` (20px) for the bottom tab bar, larger only for an empty-state illustration. They take the text color (`currentColor`), so color them through the parent's `text-*`.

### Theming: light/dark mode

The app ships a **user-facing, explicit** Light/Dark toggle — not just an app that silently respects `prefers-color-scheme` and calls it done. Full implementation detail (the `.dark` class, persistence decision) lives in [ui-styling-strategy.md](ui-styling-strategy.md#theming-lightdark-mode-mvp-requirement); what matters for mockups:

- **Every screen needs both a light and a dark mockup frame** — not just the app shell. Both bind to the same **Design Tokens** variables; the dark frame only switches the collection's mode to **Dark**. Same anatomy, spacing and layout, never a separately hand-tuned dark design.
- **Toggle placement**: nav bar, next to the locale switcher, on every screen — see [App shell & navigation](#app-shell--navigation) below.
- **No screen-specific dark-mode exceptions** — if a color needs adjusting for legibility in dark mode (e.g. a paint swatch border), that's a fix to make in how the swatch reads the active theme, not a one-off override on that screen.

### Component inventory (shadcn/ui components this MVP needs)

The full list — nothing outside it, per the enforcement rules above. Each is added to `src/components/ui/` with `npx shadcn@latest add <name>` when a screen first needs it:

`Button`, `Input`, `Textarea`, `Select` (single choice; a `null` item is the "All …" option), `Card`, `Dialog`, `Sheet` (mobile slide-over panel, e.g. the phone filters and paint detail), `DropdownMenu` (the avatar/account menu), `Avatar`, `Badge` (status/label chips — "Discontinued", a finish, confidence score, "Calibrated", "Exact", import status; Colorly's `info`, `success` and `warning` variants), `ToggleGroup` (segmented switches: Match's mode, EN | ES, availability), `Tabs` (Admin dashboard), `Alert` (inline notices), `Skeleton` (see [folder-structure.md](folder-structure.md#loading-states)), `Sonner` (toasts, see [error-handling-strategy.md](error-handling-strategy.md)), `Table` (Admin lists, with TanStack Table for sorting and pagination), `Pagination` (e.g. the My Recipes list), `AlertDialog` (confirm a destructive action), `Checkbox`, `Switch`, `Progress` (import progress), `Slider` (recipe ingredient ratio input), `Field` (label + control + error for React Hook Form, with `aria-invalid` and `FieldError` for validation state; see [forms-strategy.md](forms-strategy.md)). Plus small **custom compositions**, not components themselves: the theme toggle (a ghost icon `Button` that flips the `.dark` class, sun/moon icon swap — see [ui-styling-strategy.md](ui-styling-strategy.md#theming-lightdark-mode-mvp-requirement)), and the file pickers for the catalog CSV and brand logos (a styled `<input type="file">` with a `Button` and, for the import, `Progress`).

### App shell & navigation

Two nav patterns, chosen by breakpoint, not one responsive component pretending to be both. This shell is identical on every screen except Match (full-bleed camera, see screen 2's note) — screen wireframes below show page *content* only and don't redraw this header each time:

```
Mobile shell (< 768px)                    Desktop shell (≥ 1024px)
┌─────────────────────────┐              ┌─────────────────────────────────────────────┐
│ [Logo]         [🌙][👤] │              │ [Logo]   🧭Explore 📷Match 📋Recipes 📦Existences ♥Favorites  [🌙][EN|ES][👤]│
├─────────────────────────┤              ├─────────────────────────────────────────────┤
│                           │              │                                                 │
│      (page content)       │              │                (page content)                  │
│                           │              │                                                 │
├─────────────────────────┤              └─────────────────────────────────────────────┘
│ [🧭][📷][📋][📦][♥]     │  ← bottom tab bar (5)
└─────────────────────────┘
```

- **Mobile (< 768px)**: bottom tab bar, 5 destinations (the practical maximum for a bottom bar) — mirrors the onboarding tour's own 5 target elements in [onboarding-strategy.md](onboarding-strategy.md#tour-content), so the tour and the persistent nav teach the same mental model: **Explore** (`#explore-nav`, `compass`, the brands, categories and paints of the catalog, with the search box `#paint-search` inside it), **Match** (`#camera-match-nav`, camera icon, visually emphasized — it's the flagship feature), **Recipes** (your own recipes; `#create-recipe-button` lives on this tab), **Existences** (`#existences-nav`, `package`, the paints you own, filled by scanning — screen 11, pendings #50), **Favorites** (`#favorites-nav`, `heart`, your favorite paints). The Favorites tab replaced Community when the community features were removed (pendings #49). Recipes, Existences and Favorites need a signed-in user; tapping either while signed out goes to sign-in. Theme toggle and avatar/account sit in the top header, not the bottom tab bar.
- **Desktop (≥ 1024px)**: top horizontal nav bar — logo left, the same 5 links centered/left, then **Admin** (`shield`) as a sixth link for the Admin role only (active on every Admin page), and theme toggle + locale switcher + avatar `DropdownMenu` right-aligned.
- **Admin entry on a phone**: the bottom bar stays at 5 tabs, so an Admin gets a `shield` icon `Button` in the header (left of the theme toggle, Admin role only) that opens `/admin`, plus the **Admin** item in the avatar menu.
- **Avatar menu (`DropdownMenu`)** (the avatar in the header, on a phone and on a desktop): **Admin** (`shield`, only when the signed-in user's token carries the `Admin` role), Account settings, My Recipes, Replay tour, then a divider and Sign out. The visible entry points to the Admin dashboard (screen 8) are the top-bar **Admin** link on a desktop and the header shield on a phone; the avatar menu item is the third way in. None of them is ever rendered for a Painter.
- **Locale switcher**: two-option toggle (EN | ES) in the nav, always visible, not buried in a settings page — matches [localization-strategy.md](i18n/localization-strategy.md)'s decision that locale is a first-class, URL-visible concern (`/en/...`, `/es/...`).
- **Theme toggle**: single ghost icon `Button` (`moon`/`sun`, swapping per active theme), always visible next to the locale switcher — same "first-class, not buried" treatment, since both are global display preferences a user reaches for often, not settings-page trivia.

---

## Screens

### 1. Explore — `/[locale]/explore` (public)

**Purpose**: the landing page and the way into the catalog. Three levels, one tap each: **brands**, then a brand's **categories** (its ranges, such as Vallejo's Model Color, Game Color, Xpress Color and Inks), then the **paints** of that category as a list like the Existences list. `/[locale]` redirects here. Flow, filters and caching: [explore.md](../workflows/explore.md).

```
Level 1: brands  /explore                 Level 2: categories  /explore/vallejo
┌─────────────────────────┐              ┌─────────────────────────┐
│ #paint-search            │              │ ← Explore  Vallejo        │
│ ┌───────────────────┐   │              │ 230 paints · 4 categories │
│ │🔍 Search all paints │   │              ├─────────────────────────┤
│ └───────────────────┘   │              │ ┌───────────────────┐   │
├─────────────────────────┤              │ │ All Vallejo paints   │   │  tile → level 3, whole brand
│ ┌─────────┐ ┌─────────┐ │              │ │ 230                  │   │
│ │ Vallejo   │ │ Citadel   │ │  BrandTile:  │ └───────────────────┘   │
│ │ 230 paints│ │ 180 paints│ │  logo or name,│ ┌───────────────────┐   │
│ │ 4 ranges  │ │ 6 ranges  │ │  counts       │ │ Model Color    120  │   │  CategoryTile: name, count,
│ └─────────┘ └─────────┘ │              │ │ ●●●●●               │   │  five preview swatches
│ ┌─────────┐ ┌─────────┐ │              │ └───────────────────┘   │
│ │ AK        │ │ Monument  │ │              │ ┌───────────────────┐   │
│ │ 0 paints  │ │ ...       │ │              │ │ Game Color      90  │   │
│ └─────────┘ └─────────┘ │              │ │ ●●●●●               │   │
└─────────────────────────┘              │ └───────────────────┘   │
                                          └─────────────────────────┘

Level 3: paints  /explore/paints?brandId=1&category=Model%20Color
┌─────────────────────────┐   ┌─────────────────────────────────────────────────────┐
│ ← Vallejo · Model Color   │   │ ← Vallejo · Model Color                  [Sort: Code ▾]│
│ 120 paints                │   │ 🔍 Search name or code…   [Color ▾][Finish ▾][Mine ▾]  │
│ 🔍 Search name or code…   │   │ ● White · Black · Red · … colour chips (family)        │
│ [Filters (2)]  [Sort ▾]   │   │ 120 paints                                             │
│ ● ● ● ● ● ● ● ●  families │   ├─────────────────────────────────────────────────────┤
├─────────────────────────┤   │ ●  White            70.951 · Matt        [♡][📦]       │
│ ●  White          [♥][📦] │   │ ●  Black            70.950 · Matt        [♥][📦]       │
│    Vallejo · 70.951       │   │ ●  Red              70.947 · Matt        [♡][✓]        │
├─────────────────────────┤   │            (PaintRow list, load more)                  │
│ ●  Black          [♡][✓]  │   └─────────────────────────────────────────────────────┘
│    Vallejo · 70.950       │
│        [Load more]        │
└─────────────────────────┘
```

- **Components**:
  - Level 1: `Input` with a `search` icon (id `paint-search`, the onboarding tour selector; submitting goes to level 3 with `q`), `BrandTile` (`Card`: logo from `LogoUrl` or the name, "N paints", "N categories"; a brand with 0 paints is shown dimmed and not tappable), `Skeleton` tiles while loading.
  - Level 2: `Breadcrumb` (Explore › brand), an "All {brand} paints" tile first (this is also where a brand's paints with no category are reached), then a `CategoryTile` per category: name, count and a row of up to five small swatches from `SampleHexCodes`. A brand with no categories shows only the "All" tile.
  - Level 3: the **same row as the Existences list** (`PaintRow`: swatch from `HexCode` via inline style, name, "brand · category · brand code", `Badge`s for finish (`info`) and Discontinued (`warning`)), with two icon toggles on the right: favorite (`heart`) and Existences (`package`, filled with a check when owned), both hidden for signed-out visitors. Above the list: `Input` search, the **filter bar** below, a result count and a sort `Dropdown`. Rows are a list, not the card grid the screen used to have, so a screen of 8 to 12 paints can be compared by name and code at a glance.
- **Filters on level 3** (the same bar is used by Favorites and Existences, see screens 6 and 11; each is a query parameter of the list endpoint, kept in the page URL so a filtered view can be shared and the back button restores it):

| Filter | Control | Parameter | Why it is on the list |
|---|---|---|---|
| Search | `Input`, debounced 300 ms | `q` | Find a paint by part of its name or by the code on the pot ("70.951" and "70951" both work). |
| Color | Row of 11 round chips (Red, Orange, Yellow, Green, Blue, Purple, Pink, Brown, White, Grey, Black), multi-select off, tap again to clear | `colorFamily` | Painters think "I need a dark green", not a code. Most useful with a brand or category chosen. |
| Mine | `ToggleGroup`: All, In my Existences, Not in my Existences (signed in only; shown as a sign-in hint otherwise) | `owned` | "What do I already have?" and "what is left to buy?". |
| Favorites | `ToggleButton` "♥ Favorites" (signed in only) | `favorite` | A shortlist across brands. |
| Finish | `Select` of finishes | `finish` | Matt, gloss and metallic are different jobs. |
| Availability | `ToggleGroup`: Any, Available, Discontinued | `discontinued` | Hide retired paints when shopping, or look for them when matching an old model. |
| Brand and category | `Select`s, only on `/explore/paints` without a brand (global search); on a brand's page the breadcrumb is the filter | `brandId`, `category` | The two levels above; brand options from `GET /api/explore/brands`, category options from `GET /api/explore/brands/{id}`. |
| Sort | `Select`: Code (default), Name, Color (rainbow order) | `sort` | Color order puts the greens together. |

  On a phone the filters collapse into one `Filters (n)` `Button` that opens a `Sheet`, with the count of active filters on the button and a "Clear all" action. The search box and the color chips stay visible.
- **Data**: `GET /api/explore/brands` (level 1), `GET /api/explore/brands/{id}` (level 2), `GET /api/paints` with the filters above (level 3). Paginated with `skip`/`take` 20, "load more" (infinite query), not numbered pages. All three are public and sent with `ETag` and `Cache-Control` ([caching-strategy.md](../architecture/caching-strategy.md)), so the browser is the cache that matters: TanStack Query `staleTime` 60 s (the API's `max-age`), `placeholderData: keepPreviousData` on level 3 so changing a filter keeps the old rows until the new ones arrive instead of flashing a skeleton, and level 2 for a brand is prefetched when its tile is hovered or in view.
- **States**: loading (`Skeleton` tiles or rows), empty brand ("Nothing here yet" tile), empty list ("No paints found" + the active filters as removable `Badge`s + "Clear all"), error (toast via [error-handling-strategy.md](error-handling-strategy.md); the last good rows stay on screen), signed out (the favorite and Existences toggles and the "Mine" and "Favorites" filters are not shown; nothing asks the visitor to sign in until they open a personal screen).
- **Favorite and Existences toggles**: the heart adds/removes the paint via `PUT`/`DELETE /api/v1/users/me/favorite-paints/{paintId}`, the box via `PUT`/`DELETE /api/v1/users/me/inventory/{paintId}`; both optimistic (the icon flips at once, flips back with an error toast on failure). Which ones are filled comes from the rows themselves: a signed-in caller's `GET /api/paints` response carries `isFavorite` and `inExistences` for each paint, so no separate "load all my favorites" request is needed. After a toggle the cached page is updated in place (`setQueryData`), not refetched.
- **Interaction**: tapping a `PaintRow` opens a `Sheet` (mobile) / `Dialog` (desktop) with full paint detail (brand code, its bottles with size, printed code and barcode, RGB/hex swatch large, release year, discontinued status) — no separate route, since [folder-structure.md](folder-structure.md) doesn't list a `paints/[id]` page. Fetches `GET /api/paints/{id}` on open (not just reusing the list's already-loaded paint — the list response doesn't carry `topEquivalencies`, only the detail endpoint does, see below).

```
Paint detail Sheet/Dialog — appended section, below the existing brand code/RGB/release-year/discontinued block
┌───────────────────────────┐
│ Similar in other brands      │
│ ┌───────────────────────┐ │
│ │●swatch Death Guard Green │ │  top 3 by confidence, ranked —
│ │  Vallejo · 92% match      │ │  see schema.md's
│ ├───────────────────────┤ │  vw_TopPaintEquivalencies
│ │●swatch Warlord Purple     │ │
│ │  AK · 88%                   │ │
│ ├───────────────────────┤ │
│ │●swatch Balor Brown         │ │
│ │  Green Stuff World · 81%  │ │
│ └───────────────────────┘ │
└───────────────────────────┘
```

- **Equivalencies section components**: reuses the `Swatch` pattern (small circle from the equivalent paint's own `HexCode`, not the source paint's color) + name + brand + a confidence-score `Badge`, capped at exactly 3 rows — no "show more," since [schema.md](../database/schema.md#top-paint-equivalencies-a-view-capped-at-3) caps the query itself at top 3, there's no larger list behind it to expand into.
- **Equivalencies states**: the closest paints from other brands are always shown. If the first is a `PoorMatch`, add a "No close match" note above the list. The section doesn't render only when `topEquivalencies` is empty, which means no other brand has paints.
- **Add to Existences**: the paint detail also has a `outline` `Button` (`package`, "Add to Existences" / "In your Existences ✓" when already owned) for signed-in users — the no-camera way to add a paint you found by searching (`PUT /api/v1/users/me/inventory/{paintId}`).
- Tapping an equivalency row navigates to that paint's own detail view (same `Sheet`/`Dialog`, new `paintId`) — browsing brand-to-brand this way is a real, if secondary, use case this section enables.

### 2. Camera Color Match — `/[locale]/match`

**Purpose**: the flagship feature — point the camera at a paint pot/swatch, get ranked matches. Full flow: [camera-color-match.md](../workflows/camera-color-match.md).

**Mobile-only capture — not just "mobile-first."** A laptop's built-in webcam is front-facing, fixed in position, and built for arm's-length video calls, not for holding a small paint pot up close and steady — the entire interaction this feature depends on (see the ROI-alignment note below) assumes a handheld rear camera. So this isn't a responsive-breakpoint concern the way every other screen is: **the live capture UI only renders on a phone-class device**; desktop gets a hand-off screen instead of a redesigned/centered copy of the same capture UI. See [camera-color-match.md](../workflows/camera-color-match.md) for the device-detection approach and [mobile-pwa-strategy.md](mobile-pwa-strategy.md) for why this feature was the reason PWA installability got promoted into MVP scope in the first place.

```
Mobile (< 640px) — the only device that gets live capture
┌─────────────────────────┐
│ ← Back        Match      │
├─────────────────────────┤
│ [Measure color|Scan pot]  │   ← ToggleGroup: mode (see below)
│ [◐ Calibrate] or          │   ← Measure mode only; becomes a
│ [Calibrated ✓][Recalibrate]│     "Calibrated" Badge once done
│   ┌─────────────────┐   │   live camera feed, full-bleed
│   │                   │   │
│   │    ┌─────────┐    │   │   ← fixed ROI guide overlay (dashed box,
│   │    │  guide  │    │   │      ~20% of frame — see camera-color-extraction.md;
│   │    │  box    │    │   │      align paint surface inside this box)
│   │    └─────────┘    │   │
│   │                   │   │
│   └─────────────────┘   │
│                           │
│      ┌─────────────┐    │
│      │  ⚪ Capture  │    │   large, thumb-reachable capture button
│      └─────────────┘    │
├─────────────────────────┤
│ Results (after capture)  │
│ ┌─────────────────────┐ │
│ │●swatch Leadbelcher    │ │   ranked list, top 10, confidence
│ │Citadel · 94% match    │ │   score per match
│ ├─────────────────────┤ │
│ │● ... (x9 more)        │ │
│ └─────────────────────┘ │
└─────────────────────────┘

Desktop / non-touch (≥ 768px, or any device that fails the capability
check in camera-color-match.md) — hand-off screen, not a capture UI
┌─────────────────────────────────────────────┐
│ (inside standard app shell — this variant     │
│  keeps the shell; it isn't the flagship        │
│  full-bleed capture experience)                │
│                                                 │
│              📷  (camera, large, muted)        │
│                                                 │
│      Camera Match works best on your phone      │
│   Scan this code to open Match on your phone,   │
│         or continue browsing on desktop.         │
│                                                 │
│              ┌───────────────┐                 │
│              │  ▓▓░░▓░▓▓░░▓  │   QR code → same  │
│              │  ░▓▓░▓░░▓▓░▓  │   locale-prefixed  │
│              │  ▓░▓▓░▓▓░░▓░  │   /match URL        │
│              └───────────────┘                 │
│                                                 │
│         [Browse paints instead →]  (secondary) │
└─────────────────────────────────────────────┘
```

- **Two modes** (a `ToggleGroup` at the top — see [camera-color-extraction.md](camera-color-extraction.md#improvement-1-scan-the-pot-instead-identify-dont-measure)):
  - **Measure color** (default): the capture flow drawn above, with optional **Calibrate**.
  - **Scan pot**: the same scanner as screen 12 (barcode, Read code, Type it). The result shows the identified paint with an "Exact — identified from the pot" `Badge`, its swatch, name, brand, category and brand code, its top 3 equivalents in other brands, and **Add to Existences** for signed-in users. Use it whenever the user has the pot in hand; Measure is for swatches, painted models and pots with no readable code.
- **Calibrate** (Measure mode, optional — see [camera-color-extraction.md](camera-color-extraction.md#improvement-2-white-reference-calibration)): tapping it changes the guide text to "Point at white paper in the same light" and the capture button to **Set white**. Errors appear inline under the guide: "Too bright — move away from the light", "Too dark", "That doesn't look white". Success shows a "Calibrated" `Badge` (expires after 10 minutes, or on leaving Match) with **Recalibrate**. Without calibration, the results show a small tip: "Calibrate with white paper for better matches".
- **Components (mobile capture)**: `<video>` element (native `getUserMedia`, not a shadcn/ui component), a custom ROI overlay (`CameraCapture` component per [folder-structure.md](folder-structure.md)), `Button` (capture — large, high-contrast, positioned for one-thumb reach at the bottom third of the screen), result list reusing `PaintCard` with an added confidence-score `Badge`.
- **States (mobile capture)**: camera-permission-pending (native browser prompt), permission-denied (fallback message + a link to browser settings, since there's no in-app workaround), capturing (about half a second while 5 frames are averaged — the guide shows "Hold still…"; if the camera moved, "Hold still and try again", see [camera-color-extraction.md](camera-color-extraction.md)), matching (network call to `MatchColorQuery` — `Skeleton` list, this *does* show a loading state), no-close-match (rare, but design a "closest matches shown, none under ΔE 5" caveat state), error (toast).
- **Components (desktop hand-off)**: `Card` (the hand-off panel itself), a large `camera` icon (muted/secondary color, not the accent — this isn't a call to action, it's an explanation), a QR code image encoding the current locale-prefixed `/match` URL (client-generated, e.g. via a small QR library, or server-rendered — an implementation detail, not a design one), `Button` (`text`/secondary variant, "Browse paints instead" → routes to screen 1).
- **Why a hand-off, not a disabled state**: a plain "not available on desktop" message dead-ends the user; the QR code gives them an actual next step (pick up their phone) without leaving the page or re-typing a URL, and it's a well-understood pattern (most people have scanned a QR hand-off before). Nothing here calls `getUserMedia` on desktop at all — this is a routing/detection decision made before the camera UI would ever mount, not a graceful-degradation fallback after a permission failure.
- **This screen keeps the standard app shell on desktop** (unlike the mobile capture variant, which drops it — see below) since the hand-off panel isn't fighting for viewport space the way a live camera feed is.
- **Mobile-capture note**: this is still the one screen that deliberately drops the [standard app shell](#app-shell--navigation) (bottom tab bar, theme toggle) in favor of a minimal `← Back` header on the phone variant specifically — every pixel of vertical space goes to the camera viewport, and the bottom tab bar would sit awkwardly under the thumb-reach capture button anyway.

### 3. My Recipes — `/[locale]/recipes` (authenticated)

**Purpose**: the signed-in user's own recipes — the only recipes they can see. Replaces the former Community browse screen (pendings #49).

```
┌─────────────────────────┐
│ My Recipes   [+ New recipe]│  #create-recipe-button — the screen's
├─────────────────────────┤  one primary action
│ ┌───────────────────┐   │
│ │ RecipeCard          │   │
│ │ "Tyranid Flesh Mix" │   │
│ │ ●●● 3 ingredients    │   │  color-preview dots = ingredient swatches
│ │ edited 2d ago        │   │
│ └───────────────────┘   │
│    (x N, newest first)   │
│ ┌─────────┐              │
│ │Pagination │              │
│ └─────────┘              │
└─────────────────────────┘
```

- **Components**: `Button` ("+ New recipe", id `create-recipe-button` for the onboarding tour, routes to screen 5), `Card` (`RecipeCard` — name, ingredient-swatch dots, last-edited relative time; tap → screen 4), `Pagination`, `Skeleton` cards while loading.
- **Data**: `GET /api/v1/recipes` (`skip`/`take`) — the caller's own recipes only, read from SQL Server (`sp_ListUserRecipes`), newest first. No search box for MVP: one painter's list is short enough to scan; add a client-side name filter if lists grow.
- **States**: loading (`Skeleton` cards), empty ("You haven't saved a recipe yet" + "Create your first recipe" CTA), error (toast), signed out (redirect to sign-in — this route lives in the `(authenticated)` route group).

### 4. Recipe Detail — `/[locale]/recipes/[id]` (authenticated, owner only)

**Purpose**: one of your recipes — ingredients, description, edit/delete, and brand conversion (behind the `RecipeConversion.Enabled` flag).

```
┌─────────────────────────┐
│ "Tyranid Flesh Mix"       │
│ created 12 Mar · edited 2d │
├─────────────────────────┤
│ [Edit] [🗑 Delete]          │
│ [🔄 Convert brand]          │  target brand picked from a Select
│                                │  sourced from GET /api/v1/brands
├─────────────────────────┤
│ Ingredients                │
│ ┌───────────────────┐   │
│ │ 1. ●Leadbelcher · Citadel  0.70│   RecipeIngredientList — ordered,
│ │ 2. ●Thinner · Vallejo      0.30│   ratio per RecipeIngredients.Ratio
│ └───────────────────┘   │   (ratios sum to 1.0), brand shown
│ Description: "..."         │   alongside name
└─────────────────────────┘
```

- **Components**: `RecipeIngredientList` (each row: swatch, paint name, brand — `RecipeIngredientDto.paint.brand` — and ratio), `Button` ("Edit" → `/recipes/[id]/edit`, reusing screen 5's form pre-filled, saved with `PUT /api/v1/recipes/{id}`), `Button` (`variant="destructive"`, "Delete" → confirmation `AlertDialog` → `DELETE /api/v1/recipes/{id}`), `Button` + `Select` ("Convert brand", shown only when the `RecipeConversion.Enabled` flag is on — see [feature-flags-consumption.md](feature-flags-consumption.md)).
- **Data**: `GET /api/v1/recipes/{id}`; conversion via `GET /api/v1/recipes/{id}/convert?targetBrandId=` (see [recipe-brand-conversion.md](../workflows/recipe-brand-conversion.md)).
- **States**: loading (`Skeleton`), not-found (404 → "This recipe doesn't exist or was removed" — also what any other user's recipe id returns, by design, see [schema.md](../database/schema.md#recipe-visibility-owner-only)), deleting (confirm `AlertDialog`, then redirect to screen 3 — no success toast, the list itself shows the result), delete error (toast, stay on the page), conversion pending (inline `Skeleton` in the comparison panel; if conversion runs async, a toast arrives when it's ready, see [realtime-signalr.md](realtime-signalr.md)), render-time error handled by this route's own `error.tsx` per [error-handling-strategy.md](error-handling-strategy.md#render-time-errors-nextjs-errortsx).

### 5. Create Recipe — `/[locale]/recipes/new` (authenticated)

**Purpose**: build a new recipe — name, description, ordered ingredient list with ratios, public/private toggle.

```
┌─────────────────────────┐
│ New Recipe                 │
├─────────────────────────┤
│ Name        [___________]  │  React Hook Form + Zod,
│ Description [___________]  │  see forms-strategy.md /
│             [___________]  │  validation-strategy.md
├─────────────────────────┤
│ Ingredients   #create-recipe-button (nav anchor target)
│ ┌───────────────────┐   │
│ │ ● [Brand ▾][Add paint ▾] ratio│  useFieldArray row — Brand narrows
│ │   [═══●═══] 1.0      │   │   the paint picker's options before
│ │              [✕]     │   │   name search, + Slider for ratio
│ └───────────────────┘   │
│ [+ Add ingredient]         │
├─────────────────────────┤
│ [Save Recipe]               │
└─────────────────────────┘
```

- **Components**: `Input`/`Textarea` in a `Field`, bound via React Hook Form `Controller` (Zod-validated, `aria-invalid` and `FieldError` for errors — see [forms-strategy.md](forms-strategy.md)), `useFieldArray`-driven ingredient rows: `Select` (brand — sourced from `GET /api/brands`, optional pre-filter so a user picking "Vallejo Thinner" isn't scrolling past 400 Citadel paints first; leaving it unset searches all brands, same as today) + paint picker (reuses the paint search `Select`/combobox pattern, scoped by the selected brand when one's chosen) + `Slider` or numeric `InputText` for `Ratio`, drag-handle or up/down buttons for `Order`). There is no public/private toggle: recipes are always private.
- **Why a brand filter needed a real `Brands` table, not just a client-side `Array.from(new Set(paints.map(p => p.brand)))`**: a distinct-values list built from free text can't guarantee "Citadel" and a stray "citadel"/"Citadel " aren't silently treated as two different options — see [schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column) for the full reasoning; this dropdown is the concrete UI moment that reasoning is for.
- **Data**: `GET /api/brands` (populates the brand filter), `POST /api/v1/recipes` (`CreateRecipeCommandHandler`).
- **States**: validation errors inline (`FieldError` text under the field, per-field — not a toast, per [error-handling-strategy.md](error-handling-strategy.md)'s "validation errors already render inline, don't double-show as toast" rule), submit-pending (button disabled + a spinning `loader-circle` icon in it), submit-error (toast, form stays populated — never clear a form on failure), submit-success (redirect to the new recipe's detail page).
- **Empty state N/A** — this is a create form, not a list; the meaningful "empty" moment is zero ingredient rows, which should visually nudge toward "+ Add ingredient" rather than look broken.

### 6. Favorite Paints — `/[locale]/favorites` (authenticated)

**Purpose**: the paints the user has hearted — a quick way back to the paints they use or want to match. Reached from the **Favorites** nav tab (`#favorites-nav`). Favorites used to hold public recipes; with recipes now private it holds paints (pendings #49).

```
┌─────────────────────────┐
│ Favorite Paints            │
├─────────────────────────┤
│ 🔍 Search…  [Filters (1)]   │  the Explore filter bar
│ ● Mephiston Red     [♥][✓]  │
│   Citadel · Base · 21-03    │  same PaintRow as screen 1,
│ ● White             [♥][📦] │  heart filled
│   Vallejo · 70.951          │
│      (x N, newest first)   │
│                              │
│ (empty state)                │
│ "No favorite paints yet —   │
│  tap ♥ on any paint"         │
│  [Browse paints →]           │
└─────────────────────────┘
```

- **Components**: reuses `PaintRow` and the **filter bar** from screen 1 (heart filled), the same paint detail `Sheet`/`Dialog` on tap, `Button` (empty-state CTA → screen 1), `Skeleton` rows while loading.
- **Filters**: search (`q`), brand, category, color family, finish, availability and sort, as on screen 1, applied to the user's favorites. Favorites adds one: **Existences** (`ToggleGroup`: All, In my Existences, Not in my Existences; `owned`), the "favorites I still have to buy" view. The Favorites toggle of screen 1 is not shown here. Filters live in the page URL.
- **Data**: `GET /api/v1/users/me/favorite-paints` (the filter parameters, `skip`/`take`, "load more" like screen 1; not cached, since it changes with every heart); un-hearting calls `DELETE /api/v1/users/me/favorite-paints/{paintId}`.
- **States**: loading, empty (above), unfavorite (the card is removed optimistically; on error it comes back and a toast fires), a **discontinued** paint stays with its "Discontinued" `Badge` (that's when its equivalents matter most), a paint **removed** from the catalog by an Admin simply disappears from the list.

### 7. Account Settings — `/[locale]/account` (authenticated)

**Purpose**: the user's own settings. Reached from the avatar menu. (This used to be a tabbed "Account Dashboard" that also held My Recipes and Favorites; both now have their own nav tabs, screens 3 and 6, so this screen is settings only.) Not yet in [folder-structure.md](folder-structure.md)'s tree — add `(authenticated)/account/` there before it's built.

```
┌─────────────────────────┐
│ Account settings           │
├─────────────────────────┤
│  ┌────┐                      │
│  │ ●  │ [Change photo]      │  Avatar — 'md' (256x256) variant,
│  └────┘                      │  user icon if none set yet      
│  Preferred language [EN|ES] │  → Users.PreferredLocale
│  ─────────────────────      │
│  Account & login              │
│  [Manage account →]           │  external redirect to Entra External ID's
│                                │  own hosted profile page (email, name,
│                                │  password) — not an in-app form
│  [Replay onboarding tour]    │  → onboarding-strategy.md
│  ─────────────────────      │
│  [Delete my account]         │  → GDPR erasure, DELETE /api/v1/users/me,
│                                │    confirmation Dialog required — irreversible
└─────────────────────────┘
```

**No "Preferred brand" field here, and no email/name/password fields either** — see ["What this app owns about a user vs. what Entra owns"](../auth/authentication-strategy.md#what-this-app-owns-about-a-user-vs-what-entra-owns). Email/name/password are owned by Entra External ID, so editing them is a link out, not a form. (The app keeps a read-only copy of the email, refreshed at each sign-in, for Admin search and support; it is never shown as an editable field here.)

- **Components**: `Avatar` (the 'md' variant — see [user-avatar-storage.md](../architecture/user-avatar-storage.md) — with the `user` icon as the fallback), `Button` (ghost variant, "Change photo" — opens the native file picker), `Select` (language), `Button` (outline, "Manage account →" — `window.location` redirect to Entra External ID's hosted profile page; see [authentication-strategy.md](../auth/authentication-strategy.md#what-this-app-owns-about-a-user-vs-what-entra-owns)), `Dialog` (delete-account confirmation — a destructive, hard-to-reverse action needs explicit "type DELETE to confirm" friction, and says that all recipes and favorites are deleted too).
- **Avatar upload states**: selecting a file previews it locally (`URL.createObjectURL`) before the upload call resolves, uploading (the preview dims slightly + a small inline spinner), success (the real uploaded image replaces the preview, no toast — the visible change is confirmation enough), error (validation error inline under the control — "Photo must be between 1KB and 5MB," "Photo must be a JPEG, PNG, or WebP image," or "Photo must be at least 200x200 pixels," matching [user-avatar-storage.md](../architecture/user-avatar-storage.md)'s limits).
- **Data**: `PATCH /api/v1/users/me/locale` for the language preference (not yet in [api-contract.md](../api/api-contract.md) — a scoping gap to flag), `POST /api/v1/users/me/avatar`, `DELETE /api/v1/users/me`. "Manage account" has no API call — it's a client-side redirect to a URL from the Entra tenant configuration.

### 8. Admin Dashboard — `/[locale]/admin` (Admin role only)

**Purpose**: paint catalog, brand, user and import management. Mirrors backend `Features/Admin/` and `Features/Brands/` (the Admin routes). **Reached from the top bar's Admin link (desktop), the header shield (phone) or the avatar menu → Admin** (see "App shell & navigation"); it opens on the Paints tab.

```
┌──────────────────────────────────────┐
│ [Paints] [Brands] [Users] [Import]  ← Tabs    │
├─────────────────────────┤
│ Paints tab:                  │
│  [+ Add paint]  [🔍 search]│
│  ┌────────────────────┐   │
│  │Table: Brand|Name|Hex    │  row actions:
│  │  ...      [Edit][🚫] │   │  Edit, Discontinue (soft, not delete)
│  └────────────────────┘   │
├─────────────────────────┤
│ Users tab:                   │
│  [🔍 search users]          │
│  ┌────────────────────┐   │
│  │Table: User|Role|...    │  UserTable component per
│  │ ... [Assign role ▾] │   │  folder-structure.md, [Suspend]
│  └────────────────────┘   │  action per row (soft delete, reversible)
│                              │  and [Restore] on a suspended one
├─────────────────────────┤
│ Brands tab:                  │
│  [🔍 search]  [Add brand]   │
│  Table: Logo|Name|Slug|      │  row actions: Edit (brand Dialog),
│   Paints|Status  [✏][☁]   │  Upload logo; no delete (retire instead)
├─────────────────────────┤
│ Import tab:                  │
│  File picker: catalog CSV    │  then each import: status Badge,
│  Imports: name, Progress,    │  Progress while Processing,
│   totals, failed rows        │  failed rows table when done
│  [Rebuild search index]      │
└─────────────────────────┘
```

- **Components**: `Tabs`, `Table` with TanStack Table (sorting and pagination — `Pagination` under it), `UserTable` (per [folder-structure.md](folder-structure.md)'s `features/admin/`), `Select` (role assignment; the add/edit paint form's Brand field — sourced from `GET /api/brands`, replacing what used to be a free-text input, see [schema.md](../database/schema.md#why-a-brands-table-not-a-free-text-column), `Dialog` (add/edit paint form — reuses the paint fields from screen 1's detail `Sheet`, but editable), confirmation `Dialog` for suspend actions (soft-delete and reversible, but it locks the person out, so it's worth a confirm step).
- **Paint form: category, brand code and barcode** — the add/edit paint `Dialog` has a `Category` field (free text with the brand's existing categories as suggestions from `GET /api/brands/{id}/categories`, so one spelling is kept) and a `BrandCode` field, plus a **Bottles** list (needed by the Existences scanner): one row per bottle with `Size (ml)`, `Printed code` (only when it differs from the brand code) and `Barcode`. Most paints have one bottle or none; primers and auxiliary products have one row per size (17, 60, 250 ml). A barcode marked `barcodeDerived` shows a "not confirmed" hint, and saving the form confirms it. On a phone, each Barcode field has a `barcode` button that opens the same scanner as screen 12 in "fill this field" mode, so an Admin can fill barcodes by scanning pots.
- **Brands tab**: `Table` (logo thumbnail or "—", name, slug, paint count, `Badge` Active/Retired) and `Add brand`. The brand `Dialog` has Name, Slug (blank = made from the name), the logo (a file picker: PNG, JPEG or WebP up to 1 MB, stored as WebP fitted in 512 px, replacing the current one) or a hosted https logo address, and an `InputSwitch` "Offered in the brand pickers" (off retires the brand; its paints stay). A name or slug another brand has is shown under the fields (409). See [../workflows/admin.md](../workflows/admin.md#brands-and-logos).
- **Users tab** statuses: `Badge` Active (`success`), Suspended (`warning`, with `Restore`) or Erased (the owner erased the account; no action, it cannot be restored). An Admin's own row has no actions.
- **Import tab**: a file picker for the catalog CSV (the accepted columns listed under it), then the imports: file name, who and when, a status `Badge`, a `Progress` bar and "N of M rows" while `Processing` (polled every few seconds), totals and a `Table` of failed rows (row, brand, paint, reason) once `Completed`; and a "Rebuild search index" `Button` (once every 5 minutes). See [../workflows/database-seeding.md](../workflows/database-seeding.md).
- **Paint form, barcodes**: a barcode the import worked out shows a "Not confirmed" `Badge` (`warning`); re-saving the paint keeps it so, and a `Checkbox` "I checked these barcodes on the bottles" sends `confirmBarcodes: true` (a changed or new barcode is confirmed anyway).
- **Data**: `GET /api/v1/brands` (the paint form's Brand dropdown), `POST`/`PUT /api/v1/paints`; `POST /api/v1/admin/brands`, `PUT /api/v1/admin/brands/{id}`, `PUT /api/v1/admin/brands/{id}/logo`; `GET /api/v1/admin/users`, `PATCH /api/v1/admin/users/{id}/role`, `DELETE /api/v1/admin/users/{id}` (suspend), `POST /api/v1/admin/users/{id}/restore`; `POST /api/v1/admin/paints/imports`, `GET /api/v1/admin/paints/imports/{id}`; `POST /api/v1/admin/search/reindex`.
- **Access control note for the mockup**: this route renders nothing (or redirects) for a `Painter` role — don't mock a "you don't have access" page as if it's a real destination non-admins land on; the top-bar link, the phone shield and the avatar menu's Admin item show only to the Admin role, so a Painter never sees the way in.

### 9. Sign-in / Sign-up

**Two parts: one screen to design, one to restyle.** (1) The app's own `/login` page: themed and localized (EN/ES), a logo, a short value line and a single **Continue** `Button` that starts the `next-auth` Entra sign-in; plus a "Sign in" `Button` in the nav for anonymous users and the post-redirect loading state while `next-auth` establishes the session. (2) Microsoft Entra External ID's hosted sign-in page, which can't be redesigned but is restyled with company branding and custom CSS to match the app (logo, colors, background, light/dark, footer links); see [authentication-strategy.md](../auth/authentication-strategy.md#making-the-sign-in-page-look-like-this-app-not-microsoft). Social buttons for Google and Apple appear on that hosted page from Phase 2; the MVP is email-based.

### 10. Onboarding tour overlay

**Not a screen — an overlay on top of screen 1 (or wherever the authenticated shell first mounts).** Per [onboarding-strategy.md](onboarding-strategy.md), it's 5 sequential tooltip cards (`TourCard`, shadcn/ui `Card`/`Button`) pointing at `#paint-search`, `#camera-match-nav`, `#create-recipe-button`, `#existences-nav`, `#favorites-nav` in order, with "Skip" and "Next" actions. Mock this as an annotation layer over the Home screen frame rather than a separate frame — it's not a distinct piece of UI, it's the Home screen with a spotlight/tooltip treatment on top.

```
Step 1 of 5 — mobile, over the Home screen (screen 1)
┌─────────────────────────┐
│ [Logo]         [🌙][👤] │
│▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓│  ← dimmed scrim over the rest of the
│▓┌───────────────────┐▓▓▓│    page (NextStep's default overlay,
│▓│🔍 Search paints... │◄──┼────  not custom-drawn) — everything
│▓└───────────────────┘▓▓▓│    except the spotlighted element sits
│▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓│    under this scrim
│ ┌───────────────────┐   │
│ │🔍 Find any paint     │   │  TourCard — anchored below the
│ │Search 500+ paints    │   │  spotlighted element (side: 'bottom'
│ │across five brands by │   │  in tourSteps.tsx), same shadcn/ui
│ │name or brand.         │   │  Card/Button as the rest of the app
│ │                        │   │
│ │ ● ○ ○ ○ ○ [Skip][Next →]│   │  step-dot progress indicator +
│ └───────────────────┘   │  the two actions onboarding-strategy.md
│                           │  specifies
└─────────────────────────┘
```

- **Components**: `Card` (the `TourCard` itself — title + body copy + step-dot progress + `Button`×2), a Lucide icon inside the card (`<SearchIcon />`) matching the spotlighted nav element's own icon (not a decorative one-off — see [onboarding-strategy.md](onboarding-strategy.md)'s tour steps, whose `icon` is that Lucide component), `Button` (ghost variant, "Skip") + `Button` (default/primary, "Next →" — the tour's one screen-specific exception to "one primary action per screen" doesn't apply since this *is* the primary action while the tour is active), the dimmed backdrop and spotlight cutout (NextStep's own overlay rendering, not a custom-built scrim).
- **The other 4 steps** follow the identical card treatment, anchored at their own target (`#camera-match-nav`, `#create-recipe-button` — side `left`, `#existences-nav`, `#favorites-nav`), each with its own icon/title/copy from `onboarding-strategy.md`'s `tourSteps.ts` and the step-dot indicator advancing (`○ ● ○ ○ ○` … `○ ○ ○ ○ ●`). Not re-drawn individually here since the only things that change are the anchor position, copy, and which dot is filled.
- **States**: steps 1-4 show "Skip" + "Next →"; step 5 (the last) shows "Skip" + "Done" (or equivalent finishing label) instead of "Next →", since there's nowhere left to advance to — both `onComplete` and `onSkip` call the same `markCompleted()` per [onboarding-strategy.md](onboarding-strategy.md), so this is a copy-only difference, not a different completion path.
- **Desktop**: same card content and behavior; the anchor points differ only in *where* on screen they land (top nav links instead of a bottom tab bar) — not mocked as a separate frame set since nothing about the card itself changes, only its on-screen position, which Figma's own frame for the desktop Home shell already shows the target elements' locations for.

---

### 11. Existences — `/[locale]/existences` (authenticated)

**Purpose**: the paints the user owns (their stock), filled mostly by scanning pots with the phone. Design and decisions: [existences.md](../architecture/existences.md). Reached from the **Existences** nav tab (`#existences-nav`).

```
Mobile (< 640px)
┌──────────────────────────────┐
│ Existences                     │
├──────────────────────────────┤
│ ▥  Scan a paint                │  ScanPanel: always at the top,
│    Barcode or printed code     │  opens the scanner (screen 12)
│ [       Open scanner       ]   │  = the screen's one primary action
├──────────────────────────────┤
│ 🔍 Search…      [Filters (0)]  │  the Explore filter bar
├──────────────────────────────┤
│ 37 paints you own              │
├──────────────────────────────┤
│ ●  Mephiston Red        [♥][🗑]│  ExistenceRow: swatch (HexCode),
│    Citadel · Base · 21-03      │  name, brand · category · brand code;
├──────────────────────────────┤  right: favorite, then remove
│ ●  White                [♡][🗑]│
│    Vallejo · 70.951            │
├──────────────────────────────┤
│ ●  Leadbelcher          [♡][🗑]│
│    Citadel · 21-27             │  [Discontinued] Badge when relevant
├──────────────────────────────┤
│        [Load more]             │
└──────────────────────────────┘
```

- **Components**: `ScanPanel` (in `features/inventory/components/`): a `Card` at the top of the screen, shown both with rows and in the empty state, with a `barcode` icon, the title "Scan a paint", a one-line hint and a full-width primary `Button` "Open scanner" that goes to `/[locale]/existences/scan`. Below it, `ExistenceRow`: the **color swatch** (a small circle filled with the paint's `HexCode` via inline style — the documented swatch exception in the enforcement rules), the **name** (`font-medium`), and **brand · brand code** on a second line (`text-sm`); a "Discontinued" `Badge` (`warning`) if relevant; and **on the right**, two icon-only `ghost` `Button`s (`size="icon"`), in this order: favorite (`heart` outline / filled when favorited, `aria-label` "Add to favorites" / "Remove from favorites"), then remove (`trash-2`, `variant="destructive"`, `aria-label` "Remove from Existences"). "Load more" `Button` (text) at the bottom; `Skeleton` rows while loading. Tapping the row body (not the icons) opens the paint detail `Sidebar`/`Dialog` from screen 1.
- **Filters**: the same filter bar as screen 1 sits under the `ScanPanel` (search `q`, brand, category, color family, finish, availability, sort), applied to the paints the user owns, plus **Favorites** (`ToggleButton`, `favorite`): only favorites, or off for all. The Existences-specific "Mine" filter is not shown. The count line follows the filters ("12 of 37 paints you own"). Filters live in the page URL. `GET /api/v1/users/me/inventory` is not cached.
- **Remove**: immediate and optimistic — the row disappears and a toast with **Undo** appears for 5 seconds (re-adding is one `PUT`), rather than a confirmation `Dialog`: removing an owned paint is low-stakes and easy to reverse, unlike deleting a recipe.
- **Favorite**: toggles the paint in Favorites (screen 6) — the same favorite as everywhere else, optimistic.
- **Data**: `GET /api/v1/users/me/inventory` (the filter parameters, `skip`/`take`, newest first unless sorted; each item has `hexCode`, `name`, `brand`, `brandCode`, `category`, `finish`, `colorFamily`, `isFavorite`), `DELETE`/`PUT /api/v1/users/me/inventory/{paintId}`, `PUT`/`DELETE /api/v1/users/me/favorite-paints/{paintId}`.
- **States**: loading (`Skeleton` rows), empty ("No paints in your Existences yet — scan a pot to add it", under the `ScanPanel`), remove (optimistic + Undo toast; on error the row comes back with an error toast), a paint missing its category or brand code leaves that part out of the second line (only the brand if it has neither), error loading (toast).
- **Desktop / no camera**: the `ScanPanel` reads "Scan with your phone" and holds two buttons: "Show QR code" (outlined; a QR code to `/[locale]/existences/scan`, the same hand-off pattern as screen 2) and "Add a paint" (primary; opens the **manual entry** `Dialog`: brand `Select` + code `Input`, or search by name).

### 12. Scanner — `/[locale]/existences/scan` (authenticated, phone only)

**Purpose**: identify a paint pot with the camera and add it. Full flow: [scan-to-existences.md](../workflows/scan-to-existences.md). Like Match (screen 2), it drops the app shell for a full-bleed camera and only renders on phone-class devices.

```
┌──────────────────────────────┐
│ ← Existences        Scan      │
├──────────────────────────────┤
│   ┌──────────────────────┐   │  live rear camera, full-bleed
│   │   ┌──────────────┐   │   │
│   │   │ ▥▥ guide ▥▥  │   │   │  ← wide guide box (barcode-shaped)
│   │   └──────────────┘   │   │
│   └──────────────────────┘   │
│ Point at the barcode,          │
│ or at the paint's code         │
│ [Read code]  [Type it]         │  secondary actions
├──────────────────────────────┤
│ Found:                         │  result card (after a read)
│ ●  Mephiston Red               │
│    Citadel · Base · 21-03      │
│ [Add to Existences]            │  primary
└──────────────────────────────┘
```

- **Components**: `<video>` (shared rear-camera hook from `features/camera/`), a barcode-shaped guide overlay, `ScanResultCard` (swatch, name, brand · category · brand code · size when `matchedVolumeMl` is set, primary `Button` "Add to Existences" or a disabled "Already in your Existences"), `Button`s "Read code" (takes one photo for OCR) and "Type it" (manual entry `Dialog`), a candidate list (`ScanResultCard`×n) when OCR finds several matches.
- **Flow**: barcode decoding runs continuously; a successful read pauses the camera, vibrates, and shows the result card. After **Add**, the card collapses into a small confirmation and scanning resumes, so a user can scan a whole shelf of pots in a row.
- **States**: camera permission pending / denied (same copy and fallback as screen 2, plus "Type it"), scanning (guide box pulses), barcode found (result card), **unknown barcode** ("We don't know this barcode yet — try Read code"), reading code (photo taken, `Skeleton` card while the OCR call runs, ~1-2 s), several candidates (pick one), **nothing recognized** (shows the text that was read and opens "Type it"), already owned (card with disabled button), offline (barcode decoding still works on the device, but lookup needs the network: "You're offline — scanning needs a connection"), rate-limited (error toast "Too many reads, try again in a minute").

## Global states (apply across screens, don't re-derive per screen)

| State | Pattern | Reference |
|---|---|---|
| **Loading (route-level)** | `Skeleton` matching the shape of the real content, via `loading.tsx` | [folder-structure.md](folder-structure.md#loading-states) |
| **Loading (client query)** | Same `Skeleton` component, triggered by TanStack Query's `isPending` | [folder-structure.md](folder-structure.md#loading-states) |
| **Background job finished** | `info` toast ("Your recipe conversion is ready") — Phase 2, async conversion only | [realtime-signalr.md](realtime-signalr.md) |
| **Mutation error** | Error toast (Sonner), global, not per-form | [error-handling-strategy.md](error-handling-strategy.md) |
| **Mutation success** | No toast — every MVP mutation has a visible effect (heart fills, list updates, redirect). The opt-in success-toast pattern stays available for a future case | [error-handling-strategy.md](error-handling-strategy.md#success-toasts-opt-in-per-mutation-not-global) |
| **Validation error** | Inline `FieldError` text under the field, never also a toast | [error-handling-strategy.md](error-handling-strategy.md) |
| **Render crash** | Route-segment `error.tsx`, scoped so one broken component doesn't blank the page | [error-handling-strategy.md](error-handling-strategy.md#render-time-errors-nextjs-errortsx) |
| **Empty list** | Short explanatory copy + one clear CTA — never just a blank area | (per-screen above) |
| **Offline** | Cached last-viewed paint list / own recipes still render (service worker); anything requiring a live network call (camera match, scanning into Existences, favorites, saving a recipe) should show an explicit "you're offline" state, not hang or silently fail | [mobile-pwa-strategy.md](mobile-pwa-strategy.md) |

## Toast / notification designs

Toasts weren't previously represented as their own mockup artifact — every screen above just said "toast" in prose. This section is the missing piece: one mockup frame for the toast itself, plus a copy matrix so every success/error case in the app has an exact string to design against, not a placeholder.

### Toast frame (mount once, at the app root — not per-screen)

The `Toaster` is a single instance mounted at the root layout (per [error-handling-strategy.md](error-handling-strategy.md#why-one-toaster)), so it needs exactly **one** Figma frame, not one per screen — annotate it as an overlay that can appear on top of any screen, docked `top-right` on desktop and full-width-inset at the top on mobile (Sonner's own responsive default, not a custom position):

```
Info (toast.info)                         Error (toast.error)        
┌───────────────────────────┐            ┌───────────────────────────┐
│ ℹ  Your recipe conversion ✕│            │ ⚠  Something went wrong.  ✕│
│    is ready                │            │    Please try again.       │
└───────────────────────────┘            └───────────────────────────┘
   auto-dismiss after 5s                     auto-dismiss after 5s
   (life: 5000, per error-handling-strategy.md)  (life: 5000)
```

- **Components**: Sonner's toast only, its default anatomy (icon + title + close `✕`) — no custom layout, no custom color (the `richColors` error and info colors, not a hand-picked hex, per the [Enforcement rules](#enforcement-rules)).
- **Two severities for MVP**: `error` for failed mutations, and `info` for the background-job event ("Your recipe conversion is ready", Phase 2, async path only — see [realtime-signalr.md](realtime-signalr.md)) and the Existences remove-with-Undo toast (screen 11). No MVP flow needs a `success` toast any more: the two that used one ("Comment posted", "Link copied") were removed with the community features. Don't mock unused severities.
- Multiple toasts stack, newest on top, each dismissing independently — Sonner's default stacking behavior, not a custom queue.

### Toast copy matrix

Two kinds of copy appear here: **fixed client-side strings** (exact, deterministic — mock these verbatim) and **backend-driven strings** (the toast's text is whatever `ProblemDetails.title` the API returns, per [error-handling-strategy.md](error-handling-strategy.md#decision-sonner-shadcnuis-toast-wired-to-tanstack-querys-global-onerror) — mock these with the *representative* copy shown below so the frame reads correctly, but the real string is dynamic, not hardcoded in the frontend).

| Screen | Trigger | Severity | Copy | Kind |
|---|---|---|---|---|
| Home / Paint Browse (1) | Search request fails | error | "Something went wrong. Please try again." | backend/fallback |
| Camera Color Match (2) | Match request fails | error | "Something went wrong. Please try again." | backend/fallback |
| My Recipes (3) | List fails to load | error | "Something went wrong. Please try again." | backend/fallback |
| Recipe Detail (4) | Delete fails | error | "Couldn't delete this recipe. Please try again." | backend/fallback |
| Recipe Detail (4) | Async conversion finished (Phase 2) | info | "Your recipe conversion is ready" | fixed |
| Create Recipe (5) | Save fails (non-validation) | error | e.g. "A recipe with this name already exists" (Conflict) or the generic fallback | backend/fallback |
| Existences (11) | Paint removed | info | "Removed from Existences" + **Undo** action | fixed |
| Existences (11) | Remove/add fails | error | "Something went wrong. Please try again." | backend/fallback |
| Scanner (12) | Too many OCR reads | error | "Too many reads, try again in a minute" | backend/fallback |
| Favorite Paints (6), Home (1), Existences (11) | Favorite/unfavorite a paint fails | error | "Something went wrong. Please try again." | backend/fallback |
| Account Settings (7) | Preference save fails | error | "Something went wrong. Please try again." | backend/fallback |
| Account Settings (7) | Account deletion fails | error | "Couldn't delete your account. Please try again." | backend/fallback |
| Admin Dashboard (8) | Paint/user action fails (edit, discontinue, role change, suspend) | error | e.g. "You don't have permission to do that" (Unauthorized) or the generic fallback | backend/fallback |
| Any authenticated action while signed out | Session expired mid-action | error | "Please sign in to continue" | backend/fallback |

- **Validation errors never appear here** — a 400 with field errors renders inline (`FieldError`) only, never also a toast, per the existing "don't double-show" rule in the [Global states](#global-states-apply-across-screens-dont-re-derive-per-screen) table above.
- **Every other successful mutation in the app** (favoriting a paint, admin edits, saving or deleting a recipe) relies on its own visible state change instead of a toast — per [error-handling-strategy.md](error-handling-strategy.md#success-toasts-opt-in-per-mutation-not-global), no MVP mutation needs a success toast.
- Copy here is illustrative for backend-driven rows — if [api-contract.md](../api/api-contract.md) or a `ProblemDetails` response defines different exact wording for a given failure, that wording wins; update this table to match once it's confirmed rather than treating this as the source of truth for backend copy.

## i18n note for mockups

Every string mocked above needs an English **and** Spanish version considered before layout is finalized — Spanish UI strings commonly run 15-30% longer than English ("Preferred language" → "Idioma preferido", but some labels grow more). Design buttons/labels/nav items with headroom for that, not tightly fit to the English string length, per [localization-strategy.md](i18n/localization-strategy.md). Locale-prefixed URLs (`/en/...`, `/es/...`) don't change any layout — they're routing, not a visual concern. This applies to the [toast copy matrix](#toast--notification-designs) too — a toast's fixed-width container needs headroom for the longer Spanish string, same as any other label, and the fixed-string rows ("Your recipe conversion is ready", etc.) need an `es` translation same as any other UI copy.

## Figma handoff structure (recommended)

**Current file:** [Paint Recipe Manager — MVP Mockups](https://www.figma.com/design/AdcB25BI5XLuWr4LInPNyE/Paint-Recipe-Manager-%E2%80%94-MVP-Mockups) (single page). Updated in December 2026 to this spec: Colorly name, 5-tab navigation, no community screens, My Recipes, owner-only recipe detail, Favorite Paints, Existences (list, scanner, desktop and manual-entry dialog), and Match's Scan pot and Calibrating states. All Existences screens (list, empty, scanner, desktop, manual-entry dialog; light and dark) sit together in the **Existences** section at the top of the canvas. Added on 2026-12-18, to the right of that canvas: the **Explore** section (brands, categories, paint list with filters, paint detail with bottles; mobile and desktop, light and dark), the **Admin** section (Brands with the brand dialog, Users with suspend and restore, Import, the paint form; desktop, light and dark), **Recipe conversion**, **Sign-in** (`/login`) and **Flows** (each new workflow step by step with its API calls, starting with how an Admin opens the Admin pages). Every Admin frame's top bar has the active **Admin** link (`NavLink / Admin`, `shield`), the phone Admin frames have the header shield, `DropdownMenu / Avatar / Admin role` holds the menu entry, and the original `admin` frames show the four tabs. The first tab is **Explore** (`compass`) everywhere. The original `home` frames (a flat search list) are superseded by the Explore section.

**Restyled for shadcn/ui on 2026-12-18.** The **Design Tokens** variables now hold the values in [ui-styling-strategy.md](ui-styling-strategy.md#theme-the-design-tokens) (neutral surfaces, indigo accent, info/success/warning; Dark mode's border is white at 10%), and every frame binds to them, so a dark frame is the same frame with the collection's mode set to Dark. Type is **Geist**. Icons are **Lucide** components named `lucide/<name>` (the real `lucide-static` 1.94 SVGs, 2px stroke on a 24px grid, scaled to 1.33px at 16px), colored through their stroke. The shared pieces in **Components (Colorly)** carry their shadcn/ui names and anatomy: `Button` (`default`, `outline`, `ghost`, `destructive`; 36px, 10px radius), `Badge` (`info`, `success`, `warning`, `destructive`, `secondary`; tinted pills), `Input`, `Select`, `ToggleGroup / 3 options` and `/ Match mode` (outline, the pressed item muted), `Tabs / Admin` (muted list, active trigger on the background), `Checkbox`, `Switch`, `Progress`, and the Colorly compositions `PaintRow` and `ExistenceRow` (flat rows with a bottom border, as in the web app), `BrandTile`, `CategoryTile`, `ScanPanel`, `ScanResultCard` (cards: 14px radius, hairline border, no shadow), `Nav/BottomTabBar` and `FlowStep`. The paint detail panel is `Sheet / Paint Detail`, the avatar menus `DropdownMenu / Avatar / …`, and the toasts follow Sonner. The frames are hand-built to match shadcn/ui's `base-nova` style, not a shadcn Figma kit, so treat fine spacing as approximate and the code as the reference.


```
Colorly (Figma file)
├── 🎨 Design System        — color/type/spacing tokens (Design Tokens, Light + Dark), component set (shadcn/ui-matched)
├── 📱 Mobile · Light        — one frame per screen above, mobile breakpoint
├── 📱 Mobile · Dark          — same frames, dark theme tokens applied
├── 🖥️ Desktop · Light        — one frame per screen above, desktop breakpoint
├── 🖥️ Desktop · Dark          — same frames, dark theme tokens applied
├── 🔔 Toast                  — the single toast frame (info + error variants) from [Toast / notification designs](#toast--notification-designs), plus the copy matrix as frame annotations
└── 🧭 Flows                 — a few key user-journey flow diagrams (arrows between frames):
                                 camera color-match, create-recipe, sign-up-to-first-recipe,
                                 favorite-a-paint, scan-a-pot-into-existences
```

Four frame variants per screen (mobile/desktop × light/dark), not just two — see [Theming](#theming-lightdark-mode) above for why dark mode isn't optional polish here. In Figma, this should be a **theme swap on one underlying component set**, not four independently-drawn frames — if a dark frame needs manual touch-ups beyond swapping the theme's color tokens, that's a sign a screen used a hard-coded color somewhere instead of the theme, which is the exact mistake the [Enforcement rules](#enforcement-rules) are there to prevent.

**Exception: `match`'s desktop frame is a different screen, not a theme/breakpoint variant of the mobile one.** Per screen 2 above, desktop `match` is the QR hand-off panel, not a redesigned capture UI — name it `match-handoff` (desktop light/dark) to keep it from being confused with a responsive variant of `match` (mobile light/dark, the live capture UI) during Dev Mode handoff.

Name frames after the route (`home`, `match`, `recipes` (My Recipes), `recipes/[id]`, `recipes/new`, `favorites` (favorite paints), `existences`, `existences/scan` (phone only, like `match`), `account`, `admin`) and name components after their real code identifiers (`PaintRow`, `RecipeIngredientList`, `CameraCapture`) so that once Figma's Dev Mode MCP server is connected (see the setup steps discussed when this doc was requested), pulling design data back out maps cleanly onto the actual `features/{domain}/components/` files in [folder-structure.md](folder-structure.md) instead of needing a manual re-mapping pass.
