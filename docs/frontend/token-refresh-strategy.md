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

// Entra External ID (CIAM) uses {tenant-id}.ciamlogin.com, not login.microsoftonline.com, so the
// built-in provider's issuer is overridden. It must equal the `iss` in the tenant's metadata.
const TENANT = process.env.ENTRA_TENANT_ID!;
const ENTRA_BASE = `https://${TENANT}.ciamlogin.com/${TENANT}`;

const SESSION_MAX_MS = 7 * 24 * 60 * 60 * 1000;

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
      issuer: `${ENTRA_BASE}/v2.0`,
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
          signedInAt: Date.now(),
        };
      }

      // Entra's refresh tokens outlive 7 days, and next-auth's maxAge restarts on activity,
      // so the limit is checked here. Same flag, same forced sign-out.
      if (Date.now() - (token.signedInAt as number) > SESSION_MAX_MS) {
        return { ...token, error: 'RefreshAccessTokenError' as const };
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
      const response = await fetch(`${ENTRA_BASE}/oauth2/v2.0/token`, {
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
        // Keep the new refresh token and discard the old one.
        refreshToken: refreshed.refresh_token ?? token.refreshToken,
        error: undefined,
      };
    } catch {
      // The refresh token is dead: expired, or revoked (password change, sessions revoked).
      // Nothing left to retry with; flag it and let the client force a real sign-in.
      return { ...token, error: 'RefreshAccessTokenError' as const };
    } finally {
      refreshPromise = null; // release the lock whether it succeeded or failed
    }
  })();

  return refreshPromise;
}
```

**Why a single in-flight refresh, not one per caller**: several components can call `getSession()` around the same moment (the Axios interceptor, a page load, `SessionErrorBoundary`). Entra does not revoke a refresh token when it is used, so parallel refreshes would not fail, but the `refreshPromise` guard still turns them into one network call with one result.

**The guard is per instance, and that is enough.** If the web app is ever scaled out, two instances may refresh at the same time; both succeed. No distributed lock is needed.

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

`ENTRA_CLIENT_ID`, `ENTRA_CLIENT_SECRET`, `ENTRA_TENANT_ID`, `NEXTAUTH_SECRET` (session cookie encryption), `NEXTAUTH_URL` (the deployed app's own URL, needed for the OIDC redirect) — all server-only, set as App Service app settings per environment by Terraform (secret values as **Key Vault references** resolved by the web app's Managed Identity; see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md)'s Secrets section and [../devops/hosting-and-domain.md](../devops/hosting-and-domain.md)). None of these get a `NEXT_PUBLIC_` prefix — unlike `NEXT_PUBLIC_API_URL` ([folder-structure.md](folder-structure.md#environment-variables)), these are read only inside `lib/auth.ts`'s server-side callbacks and must never reach client-bundled JS. `ENTRA_CLIENT_SECRET` here is the frontend's own confidential-client secret for its OIDC token exchange — it belongs to the web app's own registration. The API needs no secret to validate incoming tokens. The dev values are in [authentication-strategy.md](../auth/authentication-strategy.md#the-dev-tenant-as-built). Entra's own browser session can sign a user straight back in after the 7-day sign-out; add `prompt=login` if that must mean typing the password again.

## A note on `Date.now()` here vs. the backend's `TimeProvider` rule

[backend-architecture.md](../architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly) requires injecting `TimeProvider` instead of calling `DateTime.Now`/`UtcNow` directly — that rule is specifically about **C#/.NET backend code** and doesn't extend here. `TimeProvider` is a BCL type with no JS/TypeScript equivalent, and nothing in this doc's `Date.now()` usage needs to be unit-tested against a controllable clock the way a handler's business logic does — expiry comparisons here are a straightforward "is this number less than that number" check, not logic worth a dedicated fake-clock test double.

## Package versions

```json
{
  "next-auth": "^5.0.0"
}
```
