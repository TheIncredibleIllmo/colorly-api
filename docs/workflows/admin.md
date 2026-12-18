# Workflow: Admin

The Admin dashboard (`/[locale]/admin`) manages the paint catalog and user accounts. Only the `Admin` role sees it. Screen details: [mvp-mockup-spec.md](../frontend/mvp-mockup-spec.md#8-admin-dashboard--localeadmin-admin-role-only). Importing paints from a CSV file is a [separate workflow](database-seeding.md).

> **Current implementation:** adding and editing a paint are built and need the `Admin` role ([sign-in](sign-in-and-account.md)). User management and the web screen are not built.

## Paints

An Admin adds paints **one at a time or in bulk**:

| How many | How | Details |
|---|---|---|
| One paint | `POST /api/v1/paints` (and `PUT /api/v1/paints/{id}` to edit), with the bottles of the paint if it has any | The diagram below |
| Many paints | Upload a CSV to `POST /api/v1/admin/paints/imports`; each line is checked and imported on its own, and the import can be repeated safely | [database-seeding.md](database-seeding.md) |

Both need the `Admin` role.

```mermaid
sequenceDiagram
    participant Admin
    participant API as .NET Backend
    participant DB as SQL Server

    Admin->>API: POST /api/v1/paints
    API->>API: Validate fields and bottles, normalize the barcodes
    API->>DB: EXEC sp_CreatePaint
    alt Saved
        API-->>Admin: 201 paint with its packages
    else Brand code, a bottle's barcode or name already taken
        API-->>Admin: 409
    else Invalid field or unknown brand
        API-->>Admin: 400
    end

    Admin->>API: PUT /api/v1/paints/{id} (all fields, incl. isDiscontinued)
    API->>DB: EXEC sp_UpdatePaint
    API-->>Admin: 200 paint with its packages, or 400, 404, 409
```

There is no delete. An Admin marks a paint discontinued.

Saving a paint, and importing one, also updates the search index, so the paint is searchable at once ([search-strategy.md](../architecture/search-strategy.md)). If the search index is ever wrong (the engine was down during a save, or it lost its data), an Admin calls `POST /api/v1/admin/search/reindex` to rebuild it from the database. It returns how many paints it indexed and can be called once every 5 minutes.

## Users

```mermaid
sequenceDiagram
    participant Admin
    participant API as .NET Backend
    participant Graph as Microsoft Graph
    participant DB as SQL Server

    Admin->>API: GET /api/v1/admin/users?q=
    API->>DB: Search by username or email
    API-->>Admin: Users

    Admin->>API: PATCH /api/v1/admin/users/{id}/role
    API->>Graph: Assign the app role
    API-->>Admin: 204

    Admin->>API: DELETE /api/v1/admin/users/{id}
    API->>DB: EXEC sp_SuspendUser (sets IsDeleted)
    API-->>Admin: 204
```

A new role applies when the user's token is next issued. A suspended user is no longer valid: the API answers `403` to everything they send, starting with their next request. Their data is kept so the account can be restored. That rejection arrives with [sign-in](sign-in-and-account.md). `sp_UpsertUser` already reports who is blocked.

## To settle when building

- **Restore is missing.** The role table allows it, but there is no endpoint or procedure.
- **User search has no procedure.**
