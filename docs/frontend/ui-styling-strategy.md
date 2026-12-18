# UI & Styling: shadcn/ui on Base UI + Tailwind CSS v4

**Decided 2026-12-18. Supersedes the "PrimeReact v9 + PrimeFlex + PrimeIcons" decision this file held before, which itself had replaced an earlier shadcn/ui + Tailwind decision.** It stays one file, so the decision history is in one place (the same treatment as the onborda→NextStep swap in [onboarding-strategy.md](onboarding-strategy.md)). PrimeReact, PrimeFlex and PrimeIcons are no longer part of the frontend; every other frontend doc now follows this one.

## Decision

| Choice | Why |
|---|---|
| **shadcn/ui** (CLI v4, the `base-nova` style) | Not a dependency but source code: `npx shadcn@latest add <name>` copies each component into `src/components/ui/`, where it is ours to change. There is no library version to fall behind on. Accessible behavior (focus, keyboard, ARIA) comes from the primitives underneath. |
| **Base UI** (`@base-ui/react`) as the primitives | shadcn/ui's default since July 2026. Radix is still supported, but Base UI is where new shadcn work lands. Base UI's API differs from Radix: a `render` prop instead of `asChild`, `ToggleGroup` values as arrays, and `Select` taking `items`. |
| **Tailwind CSS v4** | The styling layer that shadcn components are written in. It is configured in CSS (`globals.css`, no `tailwind.config`), and generates its styles at build time, so Server Components and Cache Components need no runtime style engine. |
| **Lucide** (`lucide-react`) | shadcn's icon set: tree-shaken SVG components (`<SearchIcon />`), sized by the parent (`size-4`) and colored with `currentColor`. |
| **Geist** (through `next/font/google`) | The `base-nova` typeface. `next/font` self-hosts it, so the browser never calls Google, and the Content Security Policy's `font-src 'self'` holds. |

### Why it changed back (2026-12-18)

PrimeReact had been chosen for its complete component set. By December 2026 the v9 line was a dead end:

- **Two majors behind.** PrimeReact 11 is a rewrite built on design tokens (dated May 2026; its docs still say "alpha"), and fixes go to the newest major.
- **Its layout layer is being retired.** PrimeTek is sunsetting PrimeFlex and now recommends Tailwind.
- **Its theming was the most work.** Each theme was a whole stylesheet copied out of `node_modules` on every install, then swapped on a `<link>`.

Staying would have forced a rewrite later, when the app is much bigger. Only Explore (about 10 components) was built, so the switch was cheapest then.

**Chakra UI v3** was the other option. It was rejected because it generates styles in the browser (Emotion): with Next 16 Cache Components it needs a style registry and, at the time, a `--webpack` workaround instead of Turbopack.

**The cost we accepted:** shadcn/ui has no ready-made data grid or file upload. The Admin tables are assembled from `Table` and TanStack Table (next to the TanStack Query we already use). The CSV and logo uploads are a styled `<input type="file">` plus `Progress`. Everything else in Colorly (phone-first lists, tiles, dialogs, the camera) is what shadcn covers well.

## Components used, by screen

| Need | shadcn/ui component (`src/components/ui/`) |
|---|---|
| Buttons, icon buttons | `Button` (`default`, `outline`, `secondary`, `ghost`, `destructive`, `link`; sizes `sm`, `default`, `lg`, `icon`) |
| Text fields | `Input`, `Textarea` |
| Single choice from a list | `Select` (an `items` list; a `null` item is the "All …" choice that clears it) |
| Segmented choice (EN \| ES, availability, Match mode) | `ToggleGroup` (`variant="outline"`, `spacing={0}`) |
| Tiles, panels | `Card` |
| Modal (paint detail, brand and paint forms, manual entry) | `Dialog` |
| Phone filters, side panel | `Sheet` |
| Avatar menu | `DropdownMenu` + `Avatar` |
| Status chips (finish, Discontinued, Suspended, import results) | `Badge`, with Colorly's `info`, `success` and `warning` variants next to `destructive` and `outline` |
| Admin tabs | `Tabs` |
| Inline notices (load error, "nothing yet") | `Alert` |
| Loading placeholders | `Skeleton` |
| Toasts | `Sonner` (see [error-handling-strategy.md](error-handling-strategy.md)) |
| Admin tables | `Table` + TanStack Table |
| Pagination | `Pagination` (Explore uses "Load more" instead) |
| Confirm a destructive action | `AlertDialog` |
| Toggles | `Switch`, `Checkbox` |
| Upload progress | `Progress` |
| Forms | `Field` (label, control, description, error) with React Hook Form; see [forms-strategy.md](forms-strategy.md) |
| Calibration slider | `Slider` |

Add a component when a screen first needs it (`npx shadcn@latest add sheet`), not ahead of time.

## Where components live

- **`src/components/ui/`**: the generated shadcn components. They are ours, and we change them when Colorly needs something different (the badge's status variants are the first change). Re-running `add` with `--overwrite` would discard those changes, so check the diff before you do.
- **`src/components/`**: the app-wide compositions: `app-header.tsx`, `theme-toggle.tsx`, `locale-switcher.tsx`, `providers.tsx`, and later `avatar-menu.tsx` and the `Toaster` mount.
- **`src/features/{domain}/components/`**: everything specific to one product domain (`PaintRow`, `BrandTile`, `CameraCapture`). Nothing moves to `components/` just because it looks reusable today.

`cn()` (class merging) comes from shadcn's `cn` package, re-exported by `src/lib/utils.ts`. Full layout: [folder-structure.md](folder-structure.md).

## Package versions

Installed on 2026-12-18:

```json
{
  "@base-ui/react": "^1.10.0",
  "lucide-react": "^1.94.0",
  "class-variance-authority": "^0.7.1",
  "cn": "^0.5.2",
  "shadcn": "^4.24.1",
  "tw-animate-css": "^1.5.0",
  "tailwindcss": "^4.3.5",
  "@tailwindcss/postcss": "^4.3.5"
}
```

The `shadcn` package is a dev dependency: `globals.css` imports its `shadcn/tailwind.css` at build time, and it provides the CLI and the MCP server. `components.json` records the style (`base-nova`), the icon set and the aliases that the CLI uses.

## Agent tooling: the shadcn MCP server and skill

Both are official and live in `colorly-web` (set up 2026-12-18):

- **MCP server** (`.mcp.json`, written by `npx shadcn@latest mcp init --client claude`): runs `npx shadcn@4.24.1 mcp`, pinned to the version in `devDependencies` (bump both together, after checking the new version's npm provenance), whose tools list, search and view registry items, fetch examples, give the `add` command, and return an audit checklist. Claude Code asks to approve the project server on its next start in `colorly-web`.
- **Skill** (`.claude/skills/shadcn`, from `npx skills add shadcn/ui`, pinned to a `shadcn-ui/ui` commit in `skills-lock.json`): teaches the agent the CLI, the Base UI vs Radix differences, forms, styling and theming rules. On load it runs `npx shadcn@latest info --json`, and that is the only command it is allowed. The skills.sh audit flags it (an automated "gptMalware" alert and a medium Snyk rating); a read of the files found one script that only reads local files and no network or secret access. Verified on 2026-12-18: the files are identical to `shadcn-ui/ui` at the pinned commit (the head of `main`, signed). Re-check after `npx skills update`, and run the `skills` CLI with `DO_NOT_TRACK=1`: it otherwise reports installs (the skill names and source repo) to skills.sh.

shadcn/ui has **no official Figma kit** (its Figma page lists community kits), so the Figma file is restyled by hand to the same tokens, not built from a shadcn library.

## Theme: the design tokens

The colors live in two places that must stay the same: the **Design Tokens** variables in the Figma file (Light and Dark modes) and the CSS variables in `colorly-web/src/app/globals.css`. The direction is clean and minimal: neutral surfaces, one indigo accent, and color reserved for paints and status.

| Token | Light | Dark | Used for |
|---|---|---|---|
| `background` | `#ffffff` | `#0a0a0a` | Page |
| `foreground` | `#0a0a0a` | `#fafafa` | Text |
| `card` | `#ffffff` | `#171717` | Cards, dialogs, menus |
| `muted` | `#f5f5f5` | `#262626` | Hover rows, pressed toggles, skeletons |
| `muted-foreground` | `#737373` | `#a3a3a3` | Secondary text |
| `border` | `#e5e5e5` | white at 10% | Borders, inputs |
| `primary` | `#4f46e5` (indigo-600) | `#818cf8` (indigo-400) | Main actions, the active tab, focus ring |
| `primary-foreground` | `#ffffff` | `#1e1b4b` | Text on `primary` |
| `destructive` | `#dc2626` | `#f87171` | Delete, errors |
| `info` | `#2563eb` | `#60a5fa` | A paint's finish |
| `success` | `#15803d` | `#4ade80` | Imported, Active |
| `warning` | `#b45309` | `#fbbf24` | Discontinued, Suspended, derived barcodes |

Status colors use the 700 shades in light mode, so small badge text on a 10% tint passes WCAG AA. Radius is `--radius: 0.625rem` (10px): buttons and inputs use `rounded-lg`, cards and dialogs `rounded-xl`, and badges are pills.

Use the tokens through Tailwind (`bg-primary`, `text-muted-foreground`, `text-warning`), never a hard-coded color. The one exception is a paint's own color, which comes from the API and is set inline.

## Theming: light/dark mode (MVP requirement)

An explicit, user-facing requirement: the app ships a visible Light/Dark toggle. Dark mode is the **`.dark` class on `<html>`**, which switches the CSS variables above (`@custom-variant dark (&:is(.dark *))` in `globals.css`). Every component reads the variables, so no screen needs its own dark styling, and none may have one (see [mvp-mockup-spec.md](mvp-mockup-spec.md#theming-lightdark-mode)).

- **Before first paint:** a small inline script in the root layout reads `localStorage` and adds `dark`, so a dark-mode visitor never sees a light flash. `<html>` carries `suppressHydrationWarning` for that reason.
- **The toggle** (`components/theme-toggle.tsx`) flips the class and saves the choice. It reads the current mode with `useSyncExternalStore` over a `MutationObserver` on the class, so it never sets state in an effect. It sits in the header next to the locale switcher.
- **No `next-themes`:** the script and the toggle are about 20 lines, and they keep the default (light) and the storage key under our control.

**Persistence: client-side only, not synced to the `Users` profile.** The choice is stored in `localStorage` (`colorly-theme`). This is the same device-scoped pattern as the tour-completion flag in [onboarding-strategy.md](onboarding-strategy.md), for the same reason: it is a low-stakes display preference, not worth a `Users.PreferredTheme` column and a sync call. `PreferredLocale` is different and *is* synced (see [schema.md](../database/schema.md)), because the locale changes what a shared recipe link shows to other people. Revisit only if users actually complain that the toggle doesn't follow them to a new device.

## Figma

The design file uses the same tokens (the **Design Tokens** collection, Light and Dark modes), Geist, Lucide icons named `lucide/<name>`, and components named after their shadcn counterparts (`Button`, `Badge`, `Input`, `Select`, `ToggleGroup`, `Tabs`, `Switch`, `Progress`, `Card` tiles). When a token changes, change it in both places. See [mvp-mockup-spec.md](mvp-mockup-spec.md#figma-handoff-structure-recommended).

## Sources

- shadcn/ui: [Base UI default (July 2026)](https://ui.shadcn.com/docs/changelog/2026-07-base-ui-default), [CLI v4 (March 2026)](https://ui.shadcn.com/docs/changelog/2026-03-cli-v4), [Next.js installation](https://ui.shadcn.com/docs/installation/next), [theming](https://ui.shadcn.com/docs/theming), [dark mode](https://ui.shadcn.com/docs/dark-mode)
- [Base UI](https://base-ui.com/react/overview/quick-start)
- [Tailwind CSS v4](https://tailwindcss.com/docs/installation/framework-guides/nextjs)
- [Lucide](https://lucide.dev/guide/packages/lucide-react)
- Why not the others: [PrimeReact v11 changelog](https://v11.primereact.org/docs/overview/gettingstarted/changelog), [PrimeFlex sunset (PrimeVue guide)](https://primevue.org/guides/primeflex), [Chakra UI with the Next.js App Router](https://chakra-ui.com/docs/get-started/frameworks/next-app)
