# Onboarding: First-Time App Tour

New doc, not in the original MVP doc. Adds a guided product tour shown the first time a user opens the app, with a manual "show me again" option for anyone who skipped or closed it.

## Decision: NextStep (`nextstepjs`), not onborda

**onborda** was the library named in the initial ask, but it doesn't hold up under the same verification standard the rest of this doc set applies to library choices: no release since December 2024, and reported broken on React 19/Next.js 15+ as of March 2026 — a real risk given [nextjs-framework.md](nextjs-framework.md) commits this project to Next.js 16 + React 19. Installing it today would likely mean `--legacy-peer-deps` or a patched fork, with no upstream fix in sight.

**NextStep** (`nextstepjs` on npm) is the replacement: same category (tooltip-driven, step-by-step product tour, animated), actively maintained (v2.3.0, released days before this doc was written), explicit Next.js App Router support, and it's built on **Motion** (the current name for what was Framer Motion — see [Motion's rename](https://motion.dev/)), not an abandoned animation dependency.

| Package | Role |
|---|---|
| `nextstepjs` | Tour engine — step config, tooltip/card rendering, `useNextStep()` control hook |
| `motion` | Peer dependency, animates step transitions (NextStep's own dependency, not something this project configures directly) |

## Where the tour lives

Wraps the authenticated app shell, not the whole app — the tour points at Recipes, Existences and Favorites, which need a signed-in user, and [authentication-strategy.md](../auth/authentication-strategy.md) already distinguishes public vs. authenticated routes:

```typescript
// app/[locale]/(authenticated)/layout.tsx
import { NextStepProvider, NextStep } from 'nextstepjs';
import { mainTourSteps } from '@/features/onboarding/tourSteps';
import { TourCard } from '@/features/onboarding/components/TourCard';
import { useOnboardingStore } from '@/features/onboarding/store/useOnboardingStore';

export default function AuthenticatedLayout({ children }: { children: React.ReactNode }) {
  const markCompleted = useOnboardingStore((s) => s.markCompleted);

  return (
    <NextStepProvider>
      <NextStep
        steps={mainTourSteps}
        cardComponent={TourCard}
        onComplete={() => markCompleted()}
        onSkip={() => markCompleted()}
      >
        {children}
      </NextStep>
    </NextStepProvider>
  );
}
```

Skip and completion are treated identically — both mean "don't auto-show this again," which is exactly the case the "replay" trigger below exists to override.

## First-time detection: localStorage, not a backend flag

The tour's shown/dismissed state is stored client-side (`localStorage`, wrapped by a Zustand store per [state-management-strategy.md](state-management-strategy.md)), not as a new `Users` column:

```typescript
// features/onboarding/store/useOnboardingStore.ts
import { create } from 'zustand';
import { persist } from 'zustand/middleware';

interface OnboardingState {
  hasCompletedTour: boolean;
  markCompleted: () => void;
  reset: () => void;
}

export const useOnboardingStore = create<OnboardingState>()(
  persist(
    (set) => ({
      hasCompletedTour: false,
      markCompleted: () => set({ hasCompletedTour: true }),
      reset: () => set({ hasCompletedTour: false }),
    }),
    { name: 'colorly:onboarding' },
  ),
);
```

This is a deliberate scope call, not an oversight: a backend-persisted flag (a `Users.HasCompletedOnboarding` column, a small boolean on the `Users` table in [schema.md](../database/schema.md)) would sync "seen the tour" across devices, at the cost of a schema change, a new endpoint, and a network round-trip before the app can even decide whether to show the tour on first paint. For an onboarding tour specifically — low stakes, not account-critical data — that cost isn't justified for MVP. Revisit only if user feedback shows the device-scoped behavior (tour reappears on a new device/browser) is actually a real complaint, not a hypothetical one.

## Replay option

A menu item, not a hidden gesture — discoverable from wherever the app's help/profile menu already lives:

PrimeReact's `Menu` (used for the account/avatar dropdown, per [ui-styling-strategy.md](ui-styling-strategy.md)) takes a declarative `model` array of `MenuItem` objects rather than JSX children the way shadcn's `DropdownMenuItem` did — so instead of a standalone component rendering a menu item, this is a small hook contributing one entry to that array:

```typescript
// features/onboarding/useReplayTourMenuItem.ts
import { useNextStep } from 'nextstepjs';
import { useOnboardingStore } from './store/useOnboardingStore';
import { useTranslations } from 'next-intl';
import type { MenuItem } from 'primereact/menuitem';

export function useReplayTourMenuItem(): MenuItem {
  const { startNextStep } = useNextStep();
  const reset = useOnboardingStore((s) => s.reset);
  const t = useTranslations('onboarding');

  return {
    label: t('replayTour'),
    icon: 'pi pi-refresh',
    command: () => { reset(); startNextStep('mainTour'); },
  };
}
```

The account/avatar `Menu`'s own `model` array spreads this in alongside Profile/My Recipes/Sign out. Calling `reset()` isn't strictly required for `startNextStep()` to work (it starts the tour regardless of stored state), but it keeps the store's `hasCompletedTour` flag honest — otherwise a user who replays the tour and then reloads mid-tour would have a stale "completed" flag from before the replay.

## Trigger on app load

```typescript
// features/onboarding/components/AutoStartTour.tsx
'use client';
import { useEffect } from 'react';
import { useNextStep } from 'nextstepjs';
import { useOnboardingStore } from '../store/useOnboardingStore';

export function AutoStartTour() {
  const { startNextStep } = useNextStep();
  const hasCompletedTour = useOnboardingStore((s) => s.hasCompletedTour);

  useEffect(() => {
    if (!hasCompletedTour) startNextStep('mainTour');
  }, [hasCompletedTour, startNextStep]);

  return null;
}
```

Mounted once in `(authenticated)/layout.tsx` alongside the provider above. Runs client-side only (`'use client'`) — the completed/skipped flag lives in `localStorage`, which doesn't exist during server rendering, so this can't be a Server Component.

## Tour content

Steps target the app's core value props from the MVP doc's feature list, not every UI element — a tour that points at everything teaches nothing:

```typescript
// features/onboarding/tourSteps.ts
import type { Tour } from 'nextstepjs';

export const mainTourSteps: Tour[] = [
  {
    tour: 'mainTour',
    steps: [
      { icon: 'pi pi-compass', title: 'onboarding.explore.title', content: 'onboarding.explore.content', selector: '#explore-nav', side: 'bottom' }, // the Explore tab; its search box is #paint-search
      { icon: 'pi pi-camera', title: 'onboarding.match.title', content: 'onboarding.match.content', selector: '#camera-match-nav', side: 'bottom' },
      { icon: 'pi pi-book', title: 'onboarding.recipes.title', content: 'onboarding.recipes.content', selector: '#create-recipe-button', side: 'left' },
      { icon: 'pi pi-box', title: 'onboarding.existences.title', content: 'onboarding.existences.content', selector: '#existences-nav', side: 'top' },
      { icon: 'pi pi-heart', title: 'onboarding.favorites.title', content: 'onboarding.favorites.content', selector: '#favorites-nav', side: 'bottom' },
    ],
  },
];
```

`title`/`content` hold **message keys**, not literal strings — resolved through `next-intl` inside `TourCard` (the custom `cardComponent` passed to `<NextStep>` above), the same pattern [localization-strategy.md](i18n/localization-strategy.md) already uses for the rest of the UI. Tour copy is application chrome, exactly the category that doc says gets translated.

**`icon` holds a PrimeIcons class, not an emoji** — a previous version of this snippet used a literal emoji character per step (and one step used `🎨`, which isn't even in [mvp-mockup-spec.md](mvp-mockup-spec.md#icon-mapping)'s icon mapping at all). `TourCard` renders it as `<i className={step.icon} />`, same as every other icon in the app; each step now reuses the *exact same* PrimeIcons class as the nav element it's pointing at (`pi-search`, `pi-camera`, `pi-book`, `pi-box`, `pi-heart`), reinforcing the connection between the tour and the persistent nav rather than teaching a one-off glyph the tour invented for itself. NextStep's `Tour`/step type accepts `icon` as a `ReactNode`, so a PrimeIcons `<i>` element (or the class string `TourCard` turns into one) satisfies its type without a fork or workaround.

```json
// messages/en.json (excerpt)
{
  "onboarding": {
    "replayTour": "Replay tour",
    "search": { "title": "Find any paint", "content": "Search 500+ paints across five brands by name or brand." },
    "match": { "title": "Match a color with your camera", "content": "Point your camera at a mini and get ranked paint matches instantly." },
    "recipes": { "title": "Save your recipes", "content": "Build and save custom paint mixes so you never forget a formula." },
    "existences": { "title": "Track the paints you own", "content": "Scan a pot's barcode or code to add it to your Existences." },
    "favorites": { "title": "Keep your favorite paints", "content": "Tap the heart on any paint to find it again in Favorites." }
  }
}
```

## Styling

`TourCard` is a custom component (PrimeReact `Card`/`Button`, per [ui-styling-strategy.md](ui-styling-strategy.md)) passed via `cardComponent` — NextStep renders whatever component you give it instead of a default tooltip, so tour cards use the same design system as the rest of the app rather than NextStep's own default styling.

## Testing

A P2 Playwright scenario (tour visibility isn't core-journey-critical the way camera match or recipe creation is): first authenticated visit shows the tour, clicking "Skip" persists across a reload, and the replay menu item reopens it regardless of prior state. Added to the scope table in [testing-strategy.md](../testing/testing-strategy.md).

## Package versions

```json
{
  "nextstepjs": "^2.3.0",
  "motion": "^12.43.0"
}
```

## Sources

[NextStep documentation](https://nextstepjs.com/docs/v1), [NextStep useNextStep hook](https://nextstepjs.com/docs/nextjs/useNextStep), [Motion (formerly Framer Motion)](https://motion.dev/).
