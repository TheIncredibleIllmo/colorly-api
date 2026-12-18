# Localization Strategy (i18n)

New requirement, not in the original pendings list — added as pendings #19 ("i18n" is short for internationalization: the 18 letters between the *i* and the *n*; pendings #18 is the unrelated Claude skills and MCP item). Scope: English (default/main) and Spanish at launch, structured so adding a third language later is a translation-file exercise, not a re-architecture.

## Decision: `next-intl` (frontend) + ASP.NET Core built-in localization (backend)

| Layer | Choice | Why |
|---|---|---|
| Frontend | `next-intl` | Purpose-built for the Next.js **App Router**, with first-class React Server Component support — `next-i18next` (the older, more commonly known option) was built around the Pages Router and its App Router support is bolted-on. Since the stack is already committed to App Router, `next-intl` avoids fighting the framework. |
| Backend | `Microsoft.Extensions.Localization` (`IStringLocalizer<T>`) | Already built into ASP.NET Core, no extra package beyond what's implicitly there — resource files (`.resx`) or JSON-backed localizers cover API error/validation messages without a new dependency |
| Database | One optional Spanish paint name, no other translation at the data layer | Brand names (Citadel) and most paint names (Leadbelcher) are proper nouns and are not translated. Some brands, Vallejo among them, publish a Spanish name for each paint next to the English one, so `Paints.NameEs` holds it when the catalog has it: the `es` locale shows `nameEs` and falls back to `name`, and search looks at both. `Name` stays the English name. See "What does NOT get localized" below for the one place this needed an actual design change (`MatchQuality`). |

## Locale routing

URL-prefixed locales: `/en/...` (default) and `/es/...`, e.g. `/es/recipes/42`. Chosen over a cookie-only approach because:
- A link to a public page (the paint catalog) renders in the language in its URL, not whatever the recipient's browser or cookie says. (This reason used to be about shareable public recipes; those were removed in pendings #49, but it still holds for the catalog.)
- Prefixed routes are independently indexable/SEO-friendly per locale, which a cookie-only strategy isn't.

`next-intl`'s middleware handles the prefix routing and redirect-to-default-locale behavior automatically.

## Locale detection & persistence, in order of precedence

1. **URL prefix**, if present (`/es/...`) — always wins, so links are stable.
2. **Signed-in user's `PreferredLocale`** (new `Users` column, see below) — applied on login if no explicit URL prefix is given.
3. **`NEXT_LOCALE` cookie** — set whenever a user manually switches language, persists across sessions for anonymous users too.
4. **`Accept-Language` header** — first-visit fallback only, before any cookie or profile preference exists.

## Backend locale propagation

The frontend sends the active locale as an `Accept-Language` header (or a lightweight `X-Locale` header, simpler to parse than full `Accept-Language` weighting) on every API call. A small ASP.NET Core middleware reads it and sets `CultureInfo.CurrentUICulture` for the request, so `IStringLocalizer` resolves the right resource file for validation/error messages coming out of the FluentValidation validators the endpoints run (see [../architecture/backend-architecture.md](../../architecture/backend-architecture.md)) without every handler needing to know about locale explicitly.

## Translation file layout

```
frontend/
  messages/
    en.json
    es.json
backend/
  Resources/
    ValidationMessages.en.resx
    ValidationMessages.es.resx
    ApiErrors.en.resx
    ApiErrors.es.resx
```

`messages/en.json` / `es.json` are namespaced by feature area (matching the MVP doc's feature list) rather than one flat file:

```json
{
  "paintSearch": { "title": "Search Paints", "placeholder": "Search by brand or name..." },
  "colorMatch": { "title": "Match a Color", "confidence": "{score}% confidence" },
  "recipes": { "create": "Create Recipe", "mine": "My Recipes" },
  "favorites": { "title": "Favorite Paints" },
  "existences": { "title": "Existences", "scanPanelTitle": "Scan a paint", "scanPanelHint": "Barcode, or the code printed on the pot", "openScanner": "Open scanner", "readCode": "Read code", "typeIt": "Type it" }
}
```

## What does NOT get localized as-is — and the one design change this forced

`sp_FindEquivalentPaints` (see [../database/schema.md](../../database/schema.md)) currently returns a hardcoded English `MatchQuality` string directly from SQL:

```sql
CASE
    WHEN DeltaE <= 1 THEN 'Imperceptible'
    WHEN DeltaE <= 2 THEN 'Excellent Match'
    ...
END AS MatchQuality
```

That has to change — baking display text into a stored procedure makes it unlocalizable without an SP edit per language. The fix: the stored procedure returns a stable **enum key** instead (`Imperceptible`, `ExcellentMatch`, `GoodMatch`, `PoorMatch` — unchanged as identifiers, just no longer treated as display text), and the frontend maps that key through `next-intl`'s messages:

```json
{ "matchQuality": { "Imperceptible": "Imperceptible", "ExcellentMatch": "Excelente coincidencia" } }
```

This is a one-line change to the existing repeatable migration (`R__sp_FindEquivalentPaints.sql`, see [../database/migration-strategy.md](../../database/migration-strategy.md)) — drop the `CASE` branch's string literals in favor of the enum key, which the DTO (`PaintMatchDto.MatchQuality`) already typed as an enum in the original API contract, so no API contract change is needed, only the SQL stops pretending the enum is display text.

**"Existences" is a product name chosen for the paint-stock section** (Spanish UI: "Existencias"); its route stays `/existences` in both languages, like every other route. See [existences.md](../../architecture/existences.md).

## What genuinely never gets translated

User-generated content — recipe names and descriptions — is never machine-translated; it's stored and displayed exactly as the author wrote it, in whichever language they used, same as any UGC platform. Localization here is strictly about the *application chrome* (labels, buttons, validation/error messages, enum display text), not content.

## Schema change

`Users` gets one new column, `PreferredLocale NVARCHAR(5) NOT NULL DEFAULT 'en'` (stores `en`/`es`, extensible to full BCP-47 tags like `es-MX` later if regional variants are ever needed) — see the updated DDL in [../database/schema.md](../../database/schema.md).

## Testing

Add a P1 Playwright scenario: switch language via the UI locale switcher, reload, verify a known string (e.g. the "Search Paints" heading) renders in Spanish, and verify the URL updates to the `/es/` prefix. See [../testing/testing-strategy.md](../../testing/testing-strategy.md).

## What's out of scope for this first pass

- Right-to-left layout support — not needed for English/Spanish, revisit if a RTL language (Arabic, Hebrew) is ever added.
- Machine translation of user-generated recipes.
- Locale-specific paint catalogs (e.g. region-specific brand names) — apart from the one Spanish name a brand publishes (`NameEs`), the paint data is brand/product-name data, not translatable text, and nothing is machine-translated.
