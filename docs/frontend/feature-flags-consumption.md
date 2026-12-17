# Feature Flag Consumption (Frontend)

[feature-flags.md](../architecture/feature-flags.md) covers the backend decision (Azure App Configuration, the evaluated-flags endpoint, naming convention, lifecycle discipline) and originally sketched a frontend approach too. This doc replaces that sketch with a full decision record, now that frontend concerns each get their own file (see [nextjs-framework.md](nextjs-framework.md) onward) — and corrects one thing the sketch got wrong against this project's own later rules.

## Decision: TanStack Query owns flags, not Zustand

The original sketch fetched flags server-side and hydrated them into "a small Zustand slice." That contradicts the boundary [state-management-strategy.md](state-management-strategy.md) itself establishes: *"if a `GET` request would need to happen to reconstruct the value, it's TanStack Query's job."* Evaluated feature flags are exactly that — server state fetched from `/api/feature-flags`, not client-only UI state. This doc fixes that inconsistency: flags are a `useQuery`, full stop, same as paint search results or a recipe.

## Typed flag names, not strings

`FeatureFlagsDto` in [api-contract.md](../api/api-contract.md) enumerates the current flags as named properties (not a generic `Record<string, boolean>`) specifically so `openapi-typescript` (see [openapi-tooling.md](../api/openapi-tooling.md)) generates a real union type from it:

```typescript
// lib/api-types.ts (generated)
export type FeatureFlagsDto = components['schemas']['FeatureFlagsDto'];
export type FeatureFlagName = keyof FeatureFlagsDto; // 'RecipeConversion.Enabled' | 'RecipeConversion.AsyncViaQueue' | 'Search.NewMatchAlgorithm'
```

A typo'd flag name (`"RecipeConversion.Enable"`, missing the `d`) is a compile error, not a silently-always-false flag at runtime — worth the small discipline of keeping the OpenAPI schema in sync with the backend's `flagNames` array (see [feature-flags.md](../architecture/feature-flags.md)'s own lifecycle-discipline section, same "add deliberately, remove deliberately" rule extends to the schema entry).

## The query hook

```typescript
// features/feature-flags/api/useFeatureFlags.ts
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/lib/api-client';
import type { FeatureFlagsDto, FeatureFlagName } from '@/lib/api-types';

export function useFeatureFlags() {
  return useQuery({
    queryKey: ['feature-flags'],
    queryFn: async () => {
      const { data } = await apiClient.get<FeatureFlagsDto>('/api/feature-flags');
      return data;
    },
    staleTime: 30_000, // matches the backend's own 30s sentinel cache — see ../architecture/feature-flags.md
  });
}

export function useFeatureFlag(name: FeatureFlagName): boolean {
  const { data } = useFeatureFlags();
  return data?.[name] ?? false; // unknown/unloaded defaults closed, never open — see "Failure mode" below
}
```

No auth token required for this endpoint (see [api-contract.md](../api/api-contract.md) — no `security` block, unlike the admin endpoints), so `useFeatureFlags()` works identically for anonymous visitors on public routes and authenticated ones.

## Server-side prefetch (no client-side waterfall)

Flags gate UI that can render on first paint (e.g. whether the async recipe-conversion path shows a progress indicator), so waiting on a client-side fetch after hydration would mean a visible layout shift. TanStack Query's standard Next.js App Router pattern — prefetch server-side, hydrate into the client cache — avoids that, and is the same pattern used for any other query that needs to be ready before first paint:

```typescript
// app/[locale]/layout.tsx
import { QueryClient, HydrationBoundary, dehydrate } from '@tanstack/react-query';
import { apiServerClient } from '@/lib/api-client';

export default async function RootLayout({ children }: { children: React.ReactNode }) {
  const queryClient = new QueryClient();

  await queryClient.prefetchQuery({
    queryKey: ['feature-flags'],
    queryFn: () => apiServerClient.get('/api/feature-flags').then((r) => r.data),
  });

  return (
    <html>
      <body>
        <HydrationBoundary state={dehydrate(queryClient)}>
          {children}
        </HydrationBoundary>
      </body>
    </html>
  );
}
```

`useFeatureFlags()` inside any client component then reads the already-hydrated cache instead of firing a new request — this is standard TanStack Query SSR behavior, not something feature-flags-specific.

## Gating UI

A small wrapper component for the common case, instead of an `if (flag)` scattered inline in every consumer:

```typescript
// features/feature-flags/components/FeatureGate.tsx
import { useFeatureFlag } from '../api/useFeatureFlags';
import type { FeatureFlagName } from '@/lib/api-types';

interface FeatureGateProps {
  flag: FeatureFlagName;
  children: React.ReactNode;
  fallback?: React.ReactNode;
}

export function FeatureGate({ flag, children, fallback = null }: FeatureGateProps) {
  return useFeatureFlag(flag) ? <>{children}</> : <>{fallback}</>;
}
```

```typescript
// usage
<FeatureGate flag="RecipeConversion.Enabled">
  <ConvertRecipeButton recipeId={recipe.id} />
</FeatureGate>
```

## Failure mode: closed, not open

If `/api/feature-flags` fails or hasn't resolved yet, `useFeatureFlag()` returns `false` (see the `?? false` above) — every flag defaults to its *off* state under uncertainty, never on. A flag gating an unfinished or risky code path should never accidentally enable itself because the flags endpoint had a bad moment; that's the opposite of what a feature flag is for.

## Local development

No separate mocking needed for local dev — the same `/api/feature-flags` endpoint runs against the local API, which reads flags from the `FeatureManagement` section of its `appsettings.Development.json` (no Azure App Configuration access from a laptop, see [feature-flags.md](../architecture/feature-flags.md#local-development)), so `useFeatureFlags()` behaves identically whether running locally or in a deployed environment.

## Testing

Unit tests (Vitest + MSW, per [unit-testing-strategy.md](unit-testing-strategy.md)) mock `/api/feature-flags` like any other endpoint:

```typescript
// features/feature-flags/api/useFeatureFlags.test.ts
http.get('*/api/feature-flags', () => HttpResponse.json({ 'RecipeConversion.Enabled': true }));
```

No dedicated Playwright scenario — flag-gated features are tested through their own journeys (e.g. the recipe-conversion scenario in [testing-strategy.md](../testing/testing-strategy.md) implicitly exercises `RecipeConversion.Enabled` being on in the test environment), not as a separate "flags work" test.

## Where this lives

`features/feature-flags/` — structurally a "feature" per [folder-structure.md](folder-structure.md) even though it's cross-cutting infrastructure rather than a product domain, because it's genuinely the same shape (one `api/` hook, one component) as every other feature folder, and forcing it into `lib/` would break that folder's "third-party SDK init only" rule.
