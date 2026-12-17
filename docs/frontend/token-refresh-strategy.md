# Token Refresh: `next-auth` + Entra External ID

Fills in what [authentication-strategy.md](../auth/authentication-strategy.md) named but didn't show: the actual mechanism behind "refresh handled silently by `next-auth`" — the `jwt` callback that talks to Entra External ID's token endpoint, how the Axios client and the SignalR connection both react to an access token expiring mid-session, and what happens when refresh itself fails. `lib/auth.ts` is the file [folder-structure.md](folder-structure.md) already names for this; this doc is its content.

## Where each piece lives

| Concern | File | New or existing |
|---|---|---|
| `next-auth` config, `jwt`/`session` callbacks, the actual refresh call | `lib/auth.ts` | New — named in [folder-structure.md](folder-structure.md), never previously filled in |
| Force sign-out when refresh fails | `components/session-error-boundary.tsx` | New |
| Retry a request once after a 401 | `lib/api-client.ts` | Existing file, response interceptor added — see [state-management-strategy.md](state-management-strategy.md) |
| Fresh token on SignalR (re)connect | `lib/signalr.ts` | Existing file, `accessTokenFactory` added — see [realtime-signalr.md](realtime-signalr.md) |

## `lib/auth.ts`: the `jwt` callback does the actual refresh

`next-auth` v5 (the App Router-native major version, matching this project's Next.js 16 — see [nextjs-framework.md](nextjs-framework.md)) centralizes provider + callback config in one file exporting `handlers`/`auth`/`signIn`/`signOut`, which is exactly what `folder-structure.md`'s `lib/auth.ts` already assumes:

```typescript
// lib/auth.ts
import NextAuth from 'next-auth';
import MicrosoftEntraID from 'next-auth/providers/microsoft-entra-id';

// Entra External ID (CIAM) uses a different authority shape than a regular Entra ID tenant —
// {subdomain}.ciamlogin.com, not login.microsoftonline.com — so the built-in provider's issuer
// is overridden rather than relying on its default.
const CIAM_AUTHORITY = `https://${process.env.ENTRA_TENANT_SUBDOMAIN}.ciamlogin.com/${process.env.ENTRA_TENANT_SUBDOMAIN}.onmicrosoft.com/v2.0`;

declare module 'next-auth' {
  interface Session {
    accessToken?: string;
    error?: 'RefreshAccessTokenError';
  }
}

export const { handlers, auth, signIn, signOut } = NextAuth({
  providers: [
    MicrosoftEntraID({
      clientId: process.env.ENTRA_CLIENT_ID!,
      clientSecret: process.env.ENTRA_CLIENT_SECRET!,
      issuer: CIAM_AUTHORITY,
      // offline_access is what makes Entra issue a refresh token at all — without it, the
      // token response only ever contains an access token, and there's nothing to refresh with.
      authorization: { params: { scope: 'openid profile email offline_access api://colorly-api/access_as_user' } },
    }),
  ],
  callbacks: {
    async jwt({ token, account }) {
      if (account) {
        // Initial sign-in only — `account` is populated exactly once, right after the OIDC
        // redirect back from Entra. expires_at is seconds-since-epoch (the OIDC token response
        // shape); stored here as milliseconds so every later comparison is a plain Date.now().
        return {
          ...token,
          accessToken: account.access_token,
          refreshToken: account.refresh_token,
          expiresAt: account.expires_at! * 1000,
        };
      }

      if (Date.now() < token.expiresAt) return token; // still valid — the common case, no network call

      return refreshAccessToken(token);
    },
    async session({ session, token }) {
      // accessToken is what lib/api-client.ts's request interceptor attaches to every API call
      // (see state-management-strategy.md); `error` is what session-error-boundary.tsx watches for.
      session.accessToken = token.accessToken as string;
      session.error = token.error as 'RefreshAccessTokenError' | undefined;
      return session;
    },
  },
});
```

### The refresh itself

```typescript
// lib/auth.ts, continued

// Module-level, not per-request — see "Why a single in-flight refresh" below.
let refreshPromise: Promise<JWT> | null = null;

async function refreshAccessToken(token: JWT): Promise<JWT> {
  if (refreshPromise) return refreshPromise; // a refresh is already underway — join it, don't start a second

  refreshPromise = (async () => {
    try {
      const response = await fetch(`${CIAM_AUTHORITY}/oauth2/v2.0/token`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
        body: new URLSearchParams({
          client_id: process.env.ENTRA_CLIENT_ID!,
          client_secret: process.env.ENTRA_CLIENT_SECRET!,
          grant_type: 'refresh_token',
          refresh_token: token.refreshToken as string,
        }),
      });

      const refreshed = await response.json();
      if (!response.ok) throw refreshed;

      return {
        ...token,
        accessToken: refreshed.access_token,
        expiresAt: Date.now() + refreshed.expires_in * 1000,
        // Entra rotates the refresh token on every use (see authentication-strategy.md) — persist
        // the NEW one. Falling back to the old token only covers a provider that doesn't rotate;
        // Entra always does, so this branch is a defensive no-op here, not the expected path.
        refreshToken: refreshed.refresh_token ?? token.refreshToken,
        error: undefined,
      };
    } catch {
      // Refresh token itself is dead — expired (7-day lifetime), already spent (a rotation race,
      // see below), or revoked (password change, Admin-forced sign-out). Nothing left to retry
      // with; flag it and let the client force a real sign-in — see session-error-boundary.tsx.
      return { ...token, error: 'RefreshAccessTokenError' as const };
    } finally {
      refreshPromise = null; // release the lock whether it succeeded or failed
    }
  })();

  return refreshPromise;
}
```

**Why a single in-flight refresh, not one per caller**: several components can independently call `getSession()` around the same moment (the Axios interceptor, a page load, `SessionErrorBoundary`) — without the `refreshPromise` guard, each would race to call Entra's token endpoint with the *same* (not-yet-rotated) refresh token, and per the rotation rule above, only the first response is guaranteed good; the others could plausibly get a rotation-race failure. Caching the in-flight promise means every concurrent caller within the same server instance awaits the *same* network call and gets the *same* result.

**This is a same-instance guarantee, not a global one — and that's an accepted MVP tradeoff, not an oversight.** On Azure App Service the web app runs as a single always-on instance at MVP scale, so the guarantee is effectively global today. If the web app is ever scaled out (or moved to a serverless/edge host), two concurrent requests can land on two different instances, each with its own `refreshPromise` module variable, so a true cross-instance race becomes possible in principle. A distributed lock (Redis-backed) would close that gap completely, but it's real infrastructure for a race that (a) only matters in the narrow multi-second window right at token expiry, and (b) Entra's own rotation grace period already absorbs in the common case — the same "don't build for a failure rate this low" judgment call as elsewhere in this doc set (see [rate-limiting-and-cors.md](../architecture/rate-limiting-and-cors.md)). Revisit only if `RefreshAccessTokenError` shows up in telemetry more than "essentially never."

## Force sign-out when refresh fails

```typescript
// components/session-error-boundary.tsx — mounted once in app/[locale]/(authenticated)/layout.tsx,
// alongside the onboarding tour provider (see onboarding-strategy.md) and AppToast (error-handling-strategy.md)
'use client';
import { useEffect } from 'react';
import { useSession, signOut } from 'next-auth/react';

export function SessionErrorBoundary() {
  const { data: session } = useSession();

  useEffect(() => {
    if (session?.error === 'RefreshAccessTokenError') {
      signOut({ callbackUrl: '/en' }); // back through the OIDC flow — same redirect a first-time sign-in uses, no separate "session expired" page
    }
  }, [session]);

  return null; // renders nothing — this component is a side effect, not UI
}
```

Deliberately not a toast or an inline message: a dead refresh token means every subsequent API call would 401 anyway, so there's nothing useful left to show inside the app shell — signing out and returning to Entra's own login page is the whole response.

## `lib/api-client.ts`: catch the 401, refresh, retry once

This extends the Axios client already specified in [state-management-strategy.md](state-management-strategy.md) — same file, same `apiClient` export, the response interceptor is what's new:

```typescript
// lib/api-client.ts
import axios from 'axios';
import { getSession, signOut } from 'next-auth/react';

export const apiClient = axios.create({ baseURL: process.env.NEXT_PUBLIC_API_URL });

apiClient.interceptors.request.use(async (config) => {
  const session = await getSession();
  if (session?.accessToken) config.headers.Authorization = `Bearer ${session.accessToken}`;
  return config;
});

apiClient.interceptors.response.use(
  (response) => response,
  async (error) => {
    const original = error.config;

    // 401 only — see authentication-strategy.md's "401 vs 403" table. A 403 means the token is
    // fine and the caller genuinely isn't allowed to do this; retrying with a "fresher" token
    // changes nothing, so 403 falls straight through to the normal MutationCache.onError toast
    // (see error-handling-strategy.md) instead of being handled here.
    if (error.response?.status === 401 && !original._retry) {
      original._retry = true; // one retry only — never loop, even if the retry itself somehow 401s again

      // Re-invokes the jwt callback in lib/auth.ts; if a refresh is already in flight (see above),
      // this awaits that same call rather than starting a second one.
      const session = await getSession();

      if (!session?.accessToken || session.error === 'RefreshAccessTokenError') {
        await signOut({ callbackUrl: '/en' }); // refresh already failed — SessionErrorBoundary would
        return Promise.reject(error);          // also catch this, but failing fast here avoids a
                                                 // pointless extra render cycle before it does
      }

      original.headers.Authorization = `Bearer ${session.accessToken}`;
      return apiClient(original); // same request, fresh token
    }

    return Promise.reject(error);
  },
);
```

## SignalR: a fresh token on every (re)connection, not just at connect time

[realtime-signalr.md](realtime-signalr.md)'s hub connection is long-lived — it easily outlives a single 15-minute access token. `accessTokenFactory` is the hook SignalR calls every time it needs to (re)authenticate, including on each automatic-reconnect attempt (`withAutomaticReconnect()`), so a token refreshed by the mechanism above is picked up without the hub connection needing to be torn down and rebuilt:

```typescript
// lib/signalr.ts
import * as signalR from '@microsoft/signalr';
import { getSession } from 'next-auth/react';

export const jobsHub = new signalR.HubConnectionBuilder()
  .withUrl(`${process.env.NEXT_PUBLIC_API_URL}/hubs/jobs`, {
    accessTokenFactory: async () => {
      const session = await getSession(); // same refresh path as the Axios interceptor above
      return session?.accessToken ?? '';
    },
  })
  .withAutomaticReconnect()
  .build();
```

No separate "SignalR-specific" refresh logic — `accessTokenFactory` is just another caller of the same `getSession()` → `jwt` callback → (if expired) `refreshAccessToken()` path everything else in this doc goes through, so there's exactly one refresh mechanism in the app, not one per subsystem.

## Environment variables

`ENTRA_CLIENT_ID`, `ENTRA_CLIENT_SECRET`, `ENTRA_TENANT_SUBDOMAIN`, `NEXTAUTH_SECRET` (session cookie encryption), `NEXTAUTH_URL` (the deployed app's own URL, needed for the OIDC redirect) — all server-only, set as App Service app settings per environment by Terraform (secret values as **Key Vault references** resolved by the web app's Managed Identity; see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md)'s Secrets section and [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md)). None of these get a `NEXT_PUBLIC_` prefix — unlike `NEXT_PUBLIC_API_URL` ([folder-structure.md](folder-structure.md#environment-variables)), these are read only inside `lib/auth.ts`'s server-side callbacks and must never reach client-bundled JS. `ENTRA_CLIENT_SECRET` here is the frontend's own confidential-client secret for its OIDC token exchange — a distinct app registration (or at least a distinct credential) from the backend API's own `Authentication--ClientSecret` in [secrets-management.md](../infrastructure/secrets-management.md), which exists to validate incoming bearer tokens, not to request them.

## A note on `Date.now()` here vs. the backend's `TimeProvider` rule

[backend-architecture.md](../architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly) requires injecting `TimeProvider` instead of calling `DateTime.Now`/`UtcNow` directly — that rule is specifically about **C#/.NET backend code** and doesn't extend here. `TimeProvider` is a BCL type with no JS/TypeScript equivalent, and nothing in this doc's `Date.now()` usage needs to be unit-tested against a controllable clock the way a handler's business logic does — expiry comparisons here are a straightforward "is this number less than that number" check, not logic worth a dedicated fake-clock test double.

## Package versions

```json
{
  "next-auth": "^5.0.0"
}
```
