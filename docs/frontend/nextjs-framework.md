# Frontend Framework: Next.js 16

Updates the original MVP doc's `NextJS 14+ (App Router)` line. Verified against current releases rather than assumed — as of writing (August 2026), Next.js 16 is the latest major version and stable, with 16.3.0 the newest release (16.2.6 was the prior stable). Pin to `^16.2` in `package.json`, not an exact patch, so security/bugfix patches apply automatically without a version-bump PR each time.

## Decision: Next.js 16, App Router, React 19

Next.js 16 over staying on 14/15 — this isn't just "take the newest number," each of these has a direct payoff for this project specifically:

| Next.js 16 change | Why it matters here |
|---|---|
| **Turbopack stable, default for `next dev`/`next build`** | Local dev server starts up to ~53% faster — matters on an 8-10 week timeline where two developers are restarting the dev server constantly |
| **React Compiler stable** (React Compiler 1.0) | Automatic memoization with zero manual `useMemo`/`useCallback` — directly relevant to the paint search/browse grid (500+ paints) and the camera color-match results list, both re-render-sensitive |
| **React 19 canary features now stable** (the `use` hook, mature Server Components) | Cleaner data-fetching in Server Components for pages that don't need client interactivity (e.g. the paint browse page's first render) |
| **Layout deduplication** | A paint browse page with dozens of paint links now downloads the shared layout once instead of once per link — real payoff for the "Browse 500+ paints" and "My Recipes" screens specifically |

App Router (not Pages Router) was already decided in the original doc and stays unchanged — Next.js 16 doesn't reopen that question, it's a version bump within the same routing model. TypeScript stays the language, unchanged.

## Upgrading

Use the official codemod-assisted path rather than a manual bump:

```bash
npx @next/codemod@canary upgrade latest
```

Since this is a from-scratch build (see the Phase 0 setup week in the [MVP doc](../general/colorly_mvp.md)), there's no existing 14/15 codebase to migrate — `create-next-app` on 16 starts clean. The codemod path matters more once this becomes a real ongoing project past MVP and 17/18 eventually ship.

## What stays a hard requirement regardless of Next.js version

- **TypeScript**, strict mode on (`"strict": true` in `tsconfig.json`) — matches the backend's nullable-reference-type enforcement described in [dev-environment-standards.md](../devops/dev-environment-standards.md), so a missed-null-check bug class is caught in the same place on both sides of the stack.
- **Azure App Service (Linux, Node)** as the deployment target, with `output: 'standalone'` and zip deploy through Azure Pipelines (Production gated by Admin approval) — see [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md) for the decision (the original doc said Vercel). Azure Container Apps is the documented alternative; Vercel remains a portable fallback.

## Content Security Policy

Set via `next.config.ts` response headers — no separate middleware, no external service:

```typescript
// next.config.ts
const cspHeader = `
  default-src 'self';
  script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval';   # WebAssembly barcode decoder for the Existences scanner
  connect-src 'self' ${process.env.NEXT_PUBLIC_API_URL} https://*.in.applicationinsights.azure.com;   # browser telemetry ingestion — verify the exact regional endpoint for the Application Insights resource
  img-src 'self' data: blob:;
  media-src 'self' blob:;
  frame-ancestors 'none';
`;

const nextConfig: NextConfig = {
  async headers() {
    return [{
      source: '/(.*)',
      headers: [{ key: 'Content-Security-Policy', value: cspHeader.replace(/\n/g, ' ').trim() }],
    }];
  },
};
```

`connect-src` explicitly allowlists the api repo's URL (see [state-management-strategy.md](state-management-strategy.md)'s `NEXT_PUBLIC_API_URL`) and Application Insights browser telemetry — nothing else, since every network call this app makes is either to that API or Azure SignalR Service's negotiated WebSocket endpoint (add `wss://*.service.signalr.net` if that turns out not to already be covered once [realtime-signalr.md](realtime-signalr.md) is implemented and the exact endpoint is known). `media-src blob:` is required for the camera color-match flow's captured video frames — see [camera-color-extraction.md](camera-color-extraction.md). `'wasm-unsafe-eval'` lets the browser compile the self-hosted ZXing WebAssembly module the Existences scanner uses on iPhones (where there's no native `BarcodeDetector`); it allows WebAssembly compilation only, not JavaScript `eval`. The `.wasm` file is served from the app's own origin, never a CDN — see [existences.md](../architecture/existences.md#1-barcode-decoded-on-the-phone).

## Related decisions

Framework choice alone doesn't cover styling, data/state, validation, or folder layout — each of those is its own file so a future change to one doesn't require touching this one:
- [ui-styling-strategy.md](ui-styling-strategy.md) — shadcn/ui on Base UI + Tailwind CSS v4
- [state-management-strategy.md](state-management-strategy.md) — TanStack Query + Zustand
- [validation-strategy.md](validation-strategy.md) — Zod
- [folder-structure.md](folder-structure.md)
- [unit-testing-strategy.md](unit-testing-strategy.md) — Vitest

Sources: [Next.js 16 blog post](https://nextjs.org/blog/next-16), [Next.js Version 16 upgrade guide](https://nextjs.org/docs/app/guides/upgrading/version-16).
