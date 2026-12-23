# Workflow: Sign-in and Account

Sign-in is handled by Microsoft Entra External ID. The app stores no passwords. Design: [authentication-strategy.md](../auth/authentication-strategy.md) and [token-refresh-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/token-refresh-strategy.md).

> **Current implementation:** both the API side (token validation, `Admin` policy, `Users` provisioning, blocked-user rejection, avatar upload, locale sync, GDPR `DELETE /users/me`) and the `colorly-web` Sign-in / Account screens (`next-auth` v5 + Entra External ID `colorly-dev`, verified via phone Dev Tunnel) are built. **Still pending:** running `scripts/setup-graph.sh` against `colorly-dev` (needed for Entra account erasure and admin role updates) and provisioning Key Vault / App Service in `dev`.

## Signing in

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App (next-auth)
    participant Entra as Entra External ID
    participant API as .NET Backend
    participant DB as SQL Server

    User->>App: Taps Sign in, then Continue
    App->>Entra: Redirect to the hosted sign-in page
    User->>Entra: Signs in or signs up with email
    Entra-->>App: Access and refresh tokens (an Admin also gets a role claim)
    App->>API: First call with the access token
    API->>DB: EXEC sp_UpsertUser (oid, email, name)
    DB-->>API: IsBlocked
    alt Suspended or erased
        API-->>App: 403
        App->>User: Signed out
    else Valid user
        API-->>App: Response
    end
```

The row is created on the first API call. Later calls only refresh the stored email copy and check that the user is still valid. The check runs on every request, so a suspension applies at once.

## Account settings (`/[locale]/account`)

| Action | How it works |
|---|---|
| Change photo | `POST /api/v1/users/me/avatar`. The API makes 64 and 256 pixel WebP copies in Blob Storage, calls `sp_UpdateUserAvatar` and deletes the old copies. See [user-avatar-storage.md](../architecture/user-avatar-storage.md) |
| Change language | `PATCH /api/v1/users/me/locale` `{ "locale": "en" \| "es" }` saves it to `Users.PreferredLocale` (204; 400 for any other value). `GET /api/v1/users/me` reads it back with the username and the two photo addresses. A cookie when signed out |
| Change password | "Forgot password?" on the sign-in page sends a code to the email |
| Change name or email | An Admin does it in the Entra admin center |
| Replay the tour | Client side only. See [onboarding-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/onboarding-strategy.md) |
| Delete account | See below |

## Deleting an account

```mermaid
sequenceDiagram
    participant User
    participant App as Next.js App
    participant API as .NET Backend
    participant DB as SQL Server
    participant Blob as Blob Storage
    participant Graph as Microsoft Graph

    User->>App: Delete my account, types DELETE
    App->>API: DELETE /api/v1/users/me
    API->>DB: EXEC sp_EraseUser (one transaction)
    API->>Blob: Delete the photo copies
    API->>Graph: Delete the Entra account
    API-->>App: 204
    App->>User: Signed out
```

`sp_EraseUser` replaces the email and username with placeholders, and deletes for good the user's recipes, projects, favorites, Existences and shopping list.

## To settle when building

- **No way to save the language yet.** There is no procedure for it, and `PATCH /api/v1/users/me/locale` is not in the API contract.
- **A failed cleanup needs a retry.** The photo and Entra deletions happen after the database transaction. If either fails, personal data stays behind.
