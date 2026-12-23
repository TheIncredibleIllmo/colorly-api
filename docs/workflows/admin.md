# Workflow: Admin

The Admin dashboard (`/[locale]/admin`) manages the paint catalog, brands, catalog imports and user accounts. Only the `Admin` role sees it. **To open it**, an Admin clicks **Admin** (shield icon) in the top bar on a desktop, or taps the shield in the header on a phone; it is also in the avatar menu. All three show only for the Admin role. the dashboard has four tabs: **Paints**, **Brands** (brands and their logos), **Users** and **Import** (catalog CSV uploads). Screen details: [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#8-admin-dashboard--localeadmin-admin-role-only). Importing paints from a CSV file is a [separate workflow](database-seeding.md).

> **Current implementation:** both the API routes (single/CSV paint CRUD, soft delete, brand CRUD + logo upload, user search/role/suspend/restore) and the `colorly-web` Admin dashboard (`Paints`, `Brands`, `Users`, `Import` tabs) are built and require the `Admin` role ([sign-in](sign-in-and-account.md)). Role assignment and Entra user deletion still need `scripts/setup-graph.sh` run against `colorly-dev`, and Azure Blob Storage is not yet provisioned in `dev` (Azurite locally).

## Paints

An Admin adds paints **one at a time or in bulk**:

| How many | How | Details |
|---|---|---|
| One paint | `POST /api/v1/paints` (and `PUT /api/v1/paints/{id}` to edit), with the bottles of the paint if it has any | The diagram below |
| Many paints | Upload a CSV to `POST /api/v1/admin/paints/imports`; each line is checked and imported on its own, and the import can be repeated safely | [database-seeding.md](database-seeding.md); an import can be cancelled and undone |

Both need the `Admin` role.

The Paints tab lists the catalog (`GET /api/v1/paints`) with brand, name, brand code, barcode (the first bottle's), color and upload date. Each column title sorts the table (`sort=brand|name|code|barcode|color|newest`), and pressing it again adds `reverse=true`.

**Deleting paints** is a soft delete: `DELETE /api/v1/admin/paints/{id}`, or `POST /api/v1/admin/paints/delete` with up to 200 ids. The row stays with `IsDeleted = 1` (a purge of old rows comes later), and every list, the search, the barcode lookup and the edit route stop showing it. A user's favorites and Existences that point at it disappear from their lists and counts but are not erased until the purge. A recipe that uses it stays, without that ingredient, and tells its owner how many ingredients were hidden (`missingIngredients`); the purge will erase those lines and must keep that count. Its bottles keep their barcodes and its brand code stays taken, so adding the same paint again answers 409 until a purge or a restore exists.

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

## Brands and logos

Brands started as reference data (migration V4: Vallejo, AK, Monument, Citadel, Green Stuff World). An Admin adds and edits them on the **Brands** tab (Admin → Brands), which calls:

| Action | Route | Notes |
|---|---|---|
| List all brands | `GET /api/v1/admin/brands` | Every brand by name with `isActive`: the retired ones too, which `GET /brands` leaves out |
| Add a brand | `POST /api/v1/admin/brands` `{ name, slug?, logoUrl? }` | The slug (used in URLs) is made from the name when left out: "Green Stuff World" → `green-stuff-world`. Name and slug are unique, ignoring case (409) |
| Edit a brand | `PUT /api/v1/admin/brands/{id}` `{ name, slug?, logoUrl?, isActive }` | The whole brand. `isActive: false` retires it: it leaves the brand pickers (`GET /brands`), and its paints stay in the catalog. Renaming updates the search documents of its paints |
| Upload its logo | `PUT /api/v1/admin/brands/{id}/logo`, multipart field `file` | PNG, JPEG or WebP, 100 bytes to 1 MB, at least 32 px a side. Stored as WebP (transparency kept), fitted in 512 × 512 without changing its shape or enlarging it, in the `brand-logos` container of the storage account that holds profile photos. The address goes in `Brands.LogoUrl`, and the previous logo is deleted. 503 when no storage account is set up |

`logoUrl` in add and edit takes an **https** address of a logo hosted elsewhere, or `null` for none; an upload sets it to the stored logo's address. Explore and the brand list show the logo at once (the catalog cache is cleared). There is no delete: retire a brand instead, since paints and recipes refer to it.

**Where the logo lives.** Locally the AppHost's storage emulator (Azurite) holds it, as it holds profile photos. In Azure the storage account is not created yet: it comes with the Terraform `dev` baseline ([../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)), together with the API's managed-identity role on it (`Avatars:ServiceUri`). Until then an Admin can set `logoUrl` to a logo hosted anywhere over https.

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

    Admin->>API: POST /api/v1/admin/users/{id}/restore
    API->>DB: EXEC sp_RestoreUser (clears IsDeleted unless erased)
    API-->>Admin: 204 (409 when the owner erased the account)
```

A new role applies when the user's token is next issued. A suspended user is no longer valid: the API answers `403` to everything they send, starting with their next request. Their data is kept, so `POST /api/v1/admin/users/{id}/restore` lets them back in with everything they had. An account its owner erased (`isErased` in the user list, `Users.ErasedAt`) cannot be restored: its personal data is gone. `sp_UpsertUser` reports who is blocked.

## Who changed what

Every Admin request that changes something is recorded in `AdminAuditLog`: who, which action, on which address, the result and when. `AdminAuditFilter` does it for all `IAdminEndpoint` routes, so a new route is covered without extra code. Reads are not recorded, and neither are bodies or search texts, because they can hold personal data. Refused requests from someone who is not an Admin are not here; they are in Application Insights.

`GET /api/v1/admin/actions?skip=&take=` lists them, newest first. Rows older than a year are deleted as new ones arrive.
