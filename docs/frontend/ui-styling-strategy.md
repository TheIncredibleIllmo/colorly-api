# UI & Styling: PrimeReact v9

**Supersedes the earlier "Tailwind CSS v4 + shadcn/ui" decision recorded in this file.** Kept as one file (not split/renamed) so the decision history stays in one place — same treatment this repo already gives a reversed decision elsewhere (e.g. the onborda→NextStep swap in [onboarding-strategy.md](onboarding-strategy.md)). shadcn/ui and Tailwind CSS are no longer part of this project's frontend stack; every other frontend doc has been updated to match (see the cross-references throughout).

## Decision: PrimeReact v9 + PrimeFlex + PrimeIcons

| Choice | Why |
|---|---|
| **PrimeReact v9** | A complete, pre-themed React component library (`npm install primereact`) — components are consumed straight from the npm package, not vendored/copied into the repo. First-class Next.js/SSR support. Ships its own accessibility support (ARIA attributes, keyboard navigation) across components, so correct a11y behavior doesn't have to be hand-rolled — relevant given this is a public consumer app (anyone can browse the paint catalog), not an internal tool. |
| **PrimeFlex** | PrimeReact's own companion utility-CSS library (`npm install primeflex`) — flexbox/grid layout, spacing, and typography utility classes (`flex`, `grid`, `col-6`, `p-3`, `gap-2`, `text-lg`, `font-semibold`, ...). Fills the same "utility classes for one-off layout/spacing" role Tailwind used to fill, from the same vendor as the component library, so naming conventions and spacing scale are consistent with the components themselves rather than fighting a separate framework's opinions. |
| **PrimeIcons** | PrimeReact's own icon font (`npm install primeicons`), used via `<i className="pi pi-search" />` — replaces Lucide, which was shadcn's icon set, not a standalone choice this project made independently. |

## Is Tailwind needed? No

PrimeReact ships its own theme CSS (see Theming below) — there's no utility-first CSS engine to install or configure alongside it, and no build-time coupling the way shadcn's components were written *as* Tailwind classes. Anywhere the old shadcn/Tailwind stack used a Tailwind utility class for layout or spacing, PrimeFlex is the direct replacement; anywhere it used a Tailwind CSS variable for color/radius/shadow, the Lara theme (below) is the replacement. Nothing is left uncovered by dropping Tailwind — it's a straight swap, not a "we removed something and haven't replaced it yet" gap.

## What replaced shadcn/ui, mapped

Every shadcn primitive named in earlier frontend docs (before this rewrite) maps to a PrimeReact component 1:1 or close to it:

| shadcn primitive (retired) | PrimeReact v9 equivalent | Import |
|---|---|---|
| `Button` | `Button` | `primereact/button` |
| `Input` | `InputText` | `primereact/inputtext` |
| `Textarea` | `InputTextarea` | `primereact/inputtextarea` |
| `Select` | `Dropdown` | `primereact/dropdown` |
| `Form` / `FormMessage` | *(no direct equivalent — see [forms-strategy.md](forms-strategy.md))* | — |
| `Card` | `Card` | `primereact/card` |
| `Dialog` | `Dialog` | `primereact/dialog` |
| `Sheet` | `Sidebar` | `primereact/sidebar` |
| `Dropdown Menu` | `Menu` (popup mode) | `primereact/menu` |
| `Avatar` | `Avatar` | `primereact/avatar` |
| `Badge` | `Tag` (status/label chips — closer semantic fit than PrimeReact's own `Badge`, which is a small numeric/dot indicator) | `primereact/tag` |
| `Tabs` | `TabView` | `primereact/tabview` |
| `Skeleton` | `Skeleton` | `primereact/skeleton` |
| `Sonner` (toast) | `Toast` (PrimeReact's own, no separate toast package needed) | `primereact/toast` |
| `Table` | `DataTable` | `primereact/datatable` |
| `Pagination` | `Paginator` | `primereact/paginator` |
| `Slider` | `Slider` | `primereact/slider` |
| `Switch` | `InputSwitch` | `primereact/inputswitch` |

`Form`/`FormMessage` is the one gap without a drop-in replacement — PrimeReact has no dedicated React-Hook-Form-aware form wrapper the way shadcn's `<Form>` was. See [forms-strategy.md](forms-strategy.md) for the actual pattern (`Controller` + `p-invalid`/`p-error`), which fills the same need without a wrapper component.

## Where components live

PrimeReact components are imported directly from the npm package — there's no "vendor the source into the repo" step the way shadcn's CLI worked, so the old `components/ui/` folder (generated primitives) no longer exists. `components/` now holds only genuinely global, hand-authored compositions:

- **`components/`** — small, app-wide compositions that don't belong to one product domain: `theme-provider.tsx` (wraps `PrimeReactProvider`), `theme-toggle.tsx` (the light/dark switch), `app-toast.tsx` (the single mounted `Toast` instance — see [error-handling-strategy.md](error-handling-strategy.md)). No `ui/` subfolder — there's nothing to vendor.
- **`features/{domain}/components/`** — everything specific to one product domain (`PaintCard`, `RecipeIngredientList`, `CameraCapture`), same as before. Never promoted to `components/` just because it looks reusable today — same anti-premature-abstraction rule the backend applies to repositories.

Full layout: [folder-structure.md](folder-structure.md).

## Package versions

```json
{
  "primereact": "^9.6.5",
  "primeicons": "^7.0.0",
  "primeflex": "^3.3.1"
}
```

`primeicons` and `primeflex` version independently of PrimeReact's own major version — verify the current stable release of each at install time rather than assuming these exact patches are still current; the important constraint is `primereact` staying on the `9.x` line (the npm `latest` dist-tag has moved past v9 — pin with `^9.x`, don't take `latest`). Checked 2026-12-18: 9.6.5 (the last 9.x) accepts React 19, so it runs on the app's React 19.3; installed are `primereact` 9.6.5, `primeflex` 3.3.1 and `primeicons` 7.0.0. PrimeReact 10 keeps the same theming model; 11 (stable since July 2026) is a new architecture with design-token themes, a separate decision if it is ever wanted.

## Setup

```typescript
// components/theme-provider.tsx
'use client';
import { PrimeReactProvider } from 'primereact/context';

export function ThemeProvider({ children }: { children: React.ReactNode }) {
  return <PrimeReactProvider>{children}</PrimeReactProvider>;
}
```

Global CSS imports (once, at the app root — e.g. `app/[locale]/layout.tsx` or a top-level `globals.css`):

```typescript
import 'primereact/resources/primereact.min.css'; // core component structure
import 'primeicons/primeicons.css';
import 'primeflex/primeflex.css';
// theme.css is NOT statically imported here — see Theming below, it's loaded
// via a <link> element so it can be swapped at runtime for light/dark.
```

## Theming: light/dark mode (MVP requirement)

An explicit, user-facing requirement, not a "doesn't look broken in dark mode" afterthought: the app ships a visible Light/Dark toggle. PrimeReact v9's theming model is fundamentally different from Tailwind/shadcn's CSS-variable approach — **themes are separate stylesheets** (`theme.css` files), and there's no built-in dark-mode class toggle the way `next-themes` provided. Switching theme means swapping which stylesheet is loaded.

**Chosen theme pair**: `lara-light-indigo` (light) / `lara-dark-indigo` (dark) — Lara is PrimeReact's cleanest, most modern built-in theme family (the closest visual match to the "clean and minimalistic" direction in [mvp-mockup-spec.md](mvp-mockup-spec.md)), indigo as the one accent color.

**Setup** — theme files must be copied into `public/themes/` (Next.js apps can't reference `node_modules` paths from a `<link>` tag) and referenced via a `<link>` element with a stable `id`:

```typescript
// app/[locale]/layout.tsx (or a custom _document equivalent)
<link id="theme-link" rel="stylesheet" href="/themes/lara-light-indigo/theme.css" />
```

**Switching**, via PrimeReact's own theme-swap API:

```typescript
// components/theme-toggle.tsx
'use client';
import { Button } from 'primereact/button';
import PrimeReact from 'primereact/api';
import { useState } from 'react';

export function ThemeToggle() {
  const [theme, setTheme] = useState<'light' | 'dark'>('light');

  const toggle = () => {
    const next = theme === 'light' ? 'dark' : 'light';
    PrimeReact.changeTheme(
      `lara-${theme}-indigo`,
      `lara-${next}-indigo`,
      'theme-link',
      () => setTheme(next),
    );
  };

  return (
    <Button text rounded onClick={toggle}>
      <i className={theme === 'dark' ? 'pi pi-sun' : 'pi pi-moon'} />
    </Button>
  );
}
```

`ThemeProvider`/the theme `<link>` live at the root layout, same level as any other app-wide provider (query client, NextAuth session). `ThemeToggle` renders in the nav, next to the locale switcher, on every screen — see [mvp-mockup-spec.md](mvp-mockup-spec.md#app-shell--navigation) for placement, and [mvp-mockup-spec.md](mvp-mockup-spec.md#theming-lightdark-mode)'s enforcement rule that dark mode is a theme swap, never a screen-specific hand-tuned pass.

**Persistence: client-side only, not synced to the `Users` profile.** The current theme name is written to `localStorage` by the app (PrimeReact's `changeTheme` itself doesn't persist anything — that's this project's own small addition on top of the toggle above), read back on next load to set the initial `<link href>` before first paint. Same device-scoped, no-backend-flag pattern already used for [onboarding-strategy.md](onboarding-strategy.md)'s tour-completion state, and for the same reason: low-stakes, not account-critical, and a `Users.PreferredTheme` column plus a sync endpoint would cost a schema change and a network round-trip to persist what's ultimately a boolean-ish display preference. This is deliberately different treatment from `PreferredLocale`, which *is* synced to the profile in [schema.md](../database/schema.md) — locale changes what content a shared recipe link renders as for *other* people (a real cross-device, cross-user concern); theme is a purely local display preference with no equivalent externally-visible effect. Revisit only if user feedback shows the device-scoped behavior (toggle doesn't follow you to a new device) is a real complaint, not a hypothetical one.

## Sources

[PrimeReact v9 installation docs](https://v9.primereact.org/installation/), [PrimeReact v9 theming docs](https://v9.primereact.org/theming/), [PrimeReact v9 icons docs](https://v9.primereact.org/icons/), [PrimeFlex documentation](https://primeflex.org/installation).
