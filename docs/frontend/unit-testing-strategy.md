# Frontend Unit Testing: Vitest

Deepens the frontend half of [testing/testing-strategy.md](../testing/testing-strategy.md)'s test pyramid, which already establishes Vitest + React Testing Library as the component-test layer and shows one example (`PaintSwatch.test.tsx`). This doc covers everything that lives *below* that in a way the shared pyramid doc doesn't have room for: config, what a unit test covers vs. what stays a Playwright E2E, and examples for the parts of the stack that doc doesn't touch — Zustand stores, Zod schemas, TanStack Query hooks.

## Why Vitest specifically

Already decided in the original MVP doc (`Testing: Vitest + React Testing Library + Playwright`); this doc doesn't reopen that choice, only specifies it fully. Vitest over Jest: Vite-native (shares transform config with the dev toolchain instead of a separate Babel/ts-jest pipeline), meaningfully faster on watch mode, and Jest-compatible APIs (`describe`/`it`/`expect`) so there's no new mental model for a team already expecting Jest-shaped tests.

**One thing worth being explicit about:** [nextjs-framework.md](nextjs-framework.md) puts Turbopack in charge of `next dev`/`next build`. Vitest runs on Vite's own transform pipeline underneath, independently — the app bundler and the test runner are two separate tools that happen to both come from the Vite ecosystem. This isn't a conflict or a leftover from before Turbopack; Next.js itself doesn't bundle a test runner, so Vitest using Vite under the hood for tests specifically is normal and expected.

## Package versions

```json
{
  "vitest": "^4.1.0",
  "@vitejs/plugin-react": "^4.3.0",
  "jsdom": "^25.0.0",
  "@testing-library/react": "^16.0.0",
  "@testing-library/jest-dom": "^6.6.0",
  "@testing-library/user-event": "^14.5.0",
  "msw": "^2.6.0"
}
```

Pinned to Vitest 4.1.x (current stable). Vitest 5.0 is in beta as of writing — not adopted until it's stable, same reasoning as every other version pin in this doc set.

## Config

```typescript
// vitest.config.ts
import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
import path from 'path';

export default defineConfig({
  plugins: [react()],
  test: {
    environment: 'jsdom',
    setupFiles: ['./vitest.setup.ts'],
    globals: true,
  },
  resolve: {
    alias: { '@': path.resolve(__dirname, './src') },
  },
});
```

```typescript
// vitest.setup.ts
import '@testing-library/jest-dom/vitest';
import { server } from './src/lib/msw/server';

beforeAll(() => server.listen());
afterEach(() => server.resetHandlers());
afterAll(() => server.close());
```

## What a Vitest unit test covers, vs. what stays E2E

| Layer | Tool | Covers |
|---|---|---|
| Component | Vitest + React Testing Library | One component, rendered in isolation, network mocked via MSW |
| Hook | Vitest + `renderHook` | One TanStack Query hook or Zustand store, in isolation |
| Schema | Vitest | One Zod schema's accept/reject behavior |
| Full journey | **Playwright** (see [testing-strategy.md](../testing/testing-strategy.md)) | Real browser, multiple components, real navigation — camera color-match end to end, create-and-edit a recipe |

The line: if a test needs more than one page or a real backend response to mean anything, it's a Playwright scenario, not a Vitest one. Reaching for Playwright to test what a Vitest component test could cover just makes the suite slower without adding confidence.

## Mocking the network: MSW, not hand-mocked `fetch`/Axios

TanStack Query hooks are tested against **Mock Service Worker** intercepting real HTTP calls at the network layer, not by mocking `apiClient.get` directly — this way the test exercises the actual Axios instance and TanStack Query's real caching/retry behavior, not a stand-in for it.

```typescript
// lib/msw/handlers.ts
import { http, HttpResponse } from 'msw';

export const handlers = [
  http.get('*/api/paints', () => HttpResponse.json([
    { id: 1, brandCode: '21-03', barcode: null, brand: 'Citadel', name: 'Mephiston Red', hexCode: '#9B0F15', rgbR: 155, rgbG: 15, rgbB: 21, isDiscontinued: false },
  ])),
];
```

```typescript
// features/paints/api/useSearchPaints.test.ts
import { renderHook, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useSearchPaints } from './useSearchPaints';

function wrapper({ children }: { children: React.ReactNode }) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
}

test('returns matching paints', async () => {
  const { result } = renderHook(() => useSearchPaints('Mephiston'), { wrapper });

  await waitFor(() => expect(result.current.isSuccess).toBe(true));
  expect(result.current.data?.[0].name).toBe('Mephiston Red');
});
```

## Testing a Zustand store

No rendering needed — a store is just a function, test it as one:

```typescript
// features/camera-match/store/useCameraMatchStore.test.ts
import { useCameraMatchStore } from './useCameraMatchStore';

test('setCapturedFrame moves step to reviewing', () => {
  const { setCapturedFrame } = useCameraMatchStore.getState();

  setCapturedFrame(new ImageData(1, 1));

  expect(useCameraMatchStore.getState().step).toBe('reviewing');
});

afterEach(() => useCameraMatchStore.getState().reset()); // stores are module-level singletons — reset between tests
```

## Testing a Zod schema

Mirrors the same edge cases the backend's `CreateRecipeValidatorTests` covers (see [testing-strategy.md](../testing/testing-strategy.md#architectural-tests-netarchtest)) — intentional symmetry, since [validation-strategy.md](validation-strategy.md) established that the same rules genuinely exist on both sides:

```typescript
// features/recipes/schemas/createRecipeSchema.test.ts
import { createRecipeSchema } from './createRecipeSchema';

test('rejects ratios that do not sum to 1.0', () => {
  const result = createRecipeSchema.safeParse({
    name: 'Necron Skin',
    ingredients: [{ paintId: 1, ratio: 0.3, order: 0 }, { paintId: 2, ratio: 0.3, order: 1 }],
  });

  expect(result.success).toBe(false);
});
```

## Coverage & CI

No new pipeline stage — `npm run test` already runs in the `colorly-web-ci` pull-request pipeline (the required check on every PR; see the PR-validation section of [ci-cd-strategy.md](../devops/ci-cd-strategy.md)) and again in `colorly-web-cd` before any deploy, separate from the api repo's own pipelines now that the two are split. Coverage threshold enforcement (`vitest --coverage`) is left unset for MVP rather than gating on an arbitrary percentage — revisit once there's a real baseline to hold steady, not before.
