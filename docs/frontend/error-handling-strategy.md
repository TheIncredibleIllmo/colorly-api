# Error Handling & Display

[forms-strategy.md](forms-strategy.md) covers field-level validation errors (`p-invalid`/`p-error`, sourced from a Zod/`zodResolver` rejection before the request even leaves the browser). This doc covers everything that doc doesn't: a mutation that reaches the backend and comes back a `Result.Failure` — a `ProblemDetails` response per [backend-architecture.md](../architecture/backend-architecture.md)'s Result pattern — and anything that throws during render. Nothing in the docs before this specified how either surfaces to the user; "no toast mechanism, no error boundary" was the gap.

## Decision: PrimeReact's own `Toast`, wired to TanStack Query's global `onError`

One place to catch a failed mutation, not a `try/catch` (or an `onError` callback) repeated in every `useMutation` call site. PrimeReact's `Toast` is ref-driven and imperative (`toastRef.current.show(...)`), not a globally-importable function the way shadcn's `Sonner` wrapper was — so it needs one small piece of plumbing to be callable from `MutationCache.onError`, which runs outside the React tree entirely: a shared ref, set once by a single `Toast` instance mounted at the app root.

```typescript
// components/app-toast.tsx — mounted once, in the root layout
'use client';
import { Toast } from 'primereact/toast';
import { toastRef } from '@/lib/toast';

export function AppToast() {
  return <Toast ref={toastRef} position="top-right" />;
}
```

```typescript
// lib/toast.ts — the shared ref + the function query-client.ts (and anything else) calls
import { createRef } from 'react';
import type { Toast } from 'primereact/toast';

export const toastRef = createRef<Toast>();

export function showErrorToast(summary: string) {
  toastRef.current?.show({ severity: 'error', summary, life: 5000 });
}

export function showSuccessToast(summary: string) {
  toastRef.current?.show({ severity: 'success', summary, life: 3000 });
}
```

```typescript
// lib/query-client.ts
import { QueryClient, MutationCache } from '@tanstack/react-query';
import { showErrorToast } from './toast';
import { parseApiError } from './parseApiError';

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: { staleTime: 60_000, retry: 2 },
  },
  mutationCache: new MutationCache({
    onError: (error) => {
      const { title, isValidation } = parseApiError(error);
      if (!isValidation) showErrorToast(title); // validation errors already render inline via p-error — don't double-show them as a toast
    },
  }),
});
```

```typescript
// lib/parseApiError.ts
import { AxiosError } from 'axios';

interface ApiError {
  title: string;
  isValidation: boolean;
}

// Mirrors the two shapes Common/Extensions/ResultExtensions.ToHttpResult() actually returns —
// see docs/architecture/backend-architecture.md ("Error handling: the Result pattern")
export function parseApiError(error: unknown): ApiError {
  if (error instanceof AxiosError && error.response) {
    const { status, data } = error.response;

    if (status === 400 && data?.errors) {
      return { title: 'Please fix the highlighted fields', isValidation: true };
    }

    if (data?.title) {
      return { title: data.title as string, isValidation: false }; // ProblemDetails shape: NotFound/Conflict/Unauthorized
    }
  }

  return { title: 'Something went wrong. Please try again.', isValidation: false }; // network failure, or a 500 from GlobalExceptionHandler
}
```

`parseApiError` is the one place that understands the backend's `ProblemDetails` shape — a `useMutation` call site never inspects `error.response` itself, it just lets `MutationCache.onError` handle the toast and reads `mutation.isError`/`mutation.isPending` for its own local UI (disabling a button, etc.).

**A 401 normally never reaches this function at all.** `lib/api-client.ts`'s response interceptor (see [token-refresh-strategy.md](token-refresh-strategy.md)) catches a 401 first, refreshes the access token, and retries the original request — `MutationCache.onError` only ever sees the *retried* request's outcome (a success, or a genuine other failure), not the original 401. The one case a 401-flavored error can still surface here is refresh itself failing: the interceptor calls `signOut()` and rejects the promise, so a query/mutation in flight at that exact moment can show a brief generic-fallback toast in the instant before the sign-out redirect completes — an acceptable, momentary artifact of the redirect, not a case worth adding special copy for. The `data?.title` branch's "Unauthorized" mention above refers to the **403** domain-authorization case (`ErrorType.Unauthorized`, see [backend-architecture.md](../architecture/backend-architecture.md#error-handling-the-result-pattern)) — a real, non-retryable error this function is meant to display as-is; see [authentication-strategy.md](../auth/authentication-strategy.md#401-vs-403--two-different-failures-and-only-one-of-them-means-refresh-and-retry) for the full 401-vs-403 distinction.

## Why global, not per-call

The alternative — an `onError` on every individual `useMutation` — means every new mutation (favoriting a paint, creating a recipe, an Admin action) has to remember to wire up error display, and inevitably one won't. A `MutationCache`-level handler makes toast-on-failure the default for every mutation in the app; a specific call site only needs its own `onError` for something *additional* to the toast (e.g. [forms-strategy.md](forms-strategy.md)'s optimistic-update rollback), not instead of it — both run, since `MutationCache.onError` fires regardless of a per-mutation handler also being present.

## Success toasts: opt-in per mutation, not global

Errors get a global handler because *every* failure needs surfacing somehow, and there's no meaningful default per-mutation success behavior the way there is for errors — a `MutationCache`-level `onSuccess` firing `showSuccessToast` on every successful mutation in the app would mean a toast every time a favorite is toggled, every admin row edit — noisy, not helpful, since successful mutations already have their own visible confirmation (a filled heart icon, an updated list, a redirect to the new recipe's page).

A success toast is worth showing only when the mutation's effect **isn't otherwise visible in the UI the user is looking at**. After the community features were removed (pendings #49) **no MVP mutation meets that bar**: the two that did ("Comment posted", and "Link copied" for the share button) went with them. `showSuccessToast` stays in `lib/toast.ts` for a future case; don't add a success toast by default just because the helper exists.

One related, non-mutation case does use a toast: when an **async recipe conversion** finishes in the background, `useConversionListener` shows an `info` toast ("Your recipe conversion is ready"), because the user may have navigated away — see [realtime-signalr.md](realtime-signalr.md). That's why `lib/toast.ts` also exports `showInfoToast`:

```typescript
// lib/toast.ts (addition)
export function showInfoToast(summary: string) {
  toastRef.current?.show({ severity: 'info', summary, life: 5000 });
}
```

## Why one ref, not a `Toast` per component

Mounting `<Toast>` more than once means more than one place a message could show up, and `MutationCache.onError` — a single, app-wide callback — has no natural way to know which instance's ref to call anyway. One `AppToast` at the root, one `toastRef`, one place every part of the app (mutation errors, a future success confirmation, anything else) calls into. This is the one piece of extra wiring PrimeReact's `Toast` needs that Sonner's own global `toast()` function didn't — a fair, small trade-off for not adding a second toast library on top of a component library that already ships one.

## Render-time errors: Next.js `error.tsx`

A component that throws during render (not a data-fetch failure — an actual bug, or an unexpected null) is a different failure mode than a mutation error, and needs a different mechanism: Next.js App Router's file-based error boundary, one per route segment that needs isolated failure (so a crash in the ingredient list doesn't take down the whole recipe detail page):

```typescript
// app/[locale]/(public)/recipes/[id]/error.tsx
'use client';
import { Button } from 'primereact/button';

export default function RecipeDetailError({ error, reset }: { error: Error; reset: () => void }) {
  return (
    <div className="p-4 text-center">
      <p>Couldn't load this recipe.</p>
      <Button onClick={reset}>Try again</Button>
    </div>
  );
}
```

`reset()` re-renders the segment rather than a full page reload — matches the "instant, no full-page navigation" feel the rest of the app already has via TanStack Query's client-side cache.

## Package versions

No addition needed — `Toast` ships as part of `primereact`, already a dependency per [ui-styling-strategy.md](ui-styling-strategy.md). This is one fewer package than the shadcn/Sonner setup it replaces, not an even trade: `sonner` was a separate npm dependency shadcn's docs recommended pairing with its own `<Toaster />` wrapper; PrimeReact's `Toast` needs neither.

## Where this lives

`lib/parseApiError.ts`, `lib/toast.ts`, `lib/query-client.ts` (extends the file already specified in [state-management-strategy.md](state-management-strategy.md)), `components/app-toast.tsx` (the one mounted `Toast` instance, alongside `theme-provider.tsx`/`theme-toggle.tsx` per [ui-styling-strategy.md](ui-styling-strategy.md#where-components-live)) — no new feature folder, since error handling is cross-cutting infrastructure, not a product domain, the same reasoning [folder-structure.md](folder-structure.md) already applies to `features/feature-flags/`.
