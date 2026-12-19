---
description: Import a paint catalog CSV into the local dev database through the Admin import
argument-hint: <path to the CSV>
---

Import the paint catalog CSV at `$ARGUMENTS` into the local database. Read `docs/workflows/database-seeding.md` first for the format and the routes.

1. Check the file exists and its header uses only the known columns (`brand`, `name`, `nameEs`, `brandCode`, `category`, `hex` or `rgbR`/`rgbG`/`rgbB`, `barcode`, `finish`, `releasedYear`, `volumeMl`, `packageCode`). Report an unknown column instead of importing.
2. The AppHost must be running (`dotnet run --project Colorlyb.AppHost`, needs Docker). If it is not, say so and stop; do not start it without asking.
3. The import route (`POST /api/v1/admin/paints/imports`) needs an Admin token. Never put a token or a tenant id in a file or in git. Ask the user how they sign in if you do not already have one.
4. Upload the file, then poll `GET /api/v1/admin/paints/imports/{id}` until it finishes and report the totals and every failed line with its reason.
