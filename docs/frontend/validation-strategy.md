# Validation: Zod

New doc — the original MVP doc didn't specify a frontend validation library, only that the backend validates. Adds Zod for client-side schema validation, and clarifies its relationship to the backend's [FluentValidation](../architecture/backend-architecture.md#pipeline-wolverine-middleware-policies-and-tracing-the-one-cross-cutting-layer).

## Decision: Zod

Zod owns schema definition and validation rules — what's valid. It's paired with **React Hook Form** for actual form state (field registration, submission, dynamic field arrays) via `@hookform/resolvers/zod`, which is now its own decision record: see [forms-strategy.md](forms-strategy.md). This doc stays scoped to the schemas themselves; forms-strategy.md covers how a schema gets wired into a form and rendered.

## Where it's used

1. **Form validation** — every form that mutates data (create/edit recipe, admin create/edit paint) gets a Zod schema, validated client-side before the request ever leaves the browser.
2. **API response validation — optional, not mandatory for MVP.** [openapi-tooling.md](../api/openapi-tooling.md) already generates compile-time TypeScript types from the backend's OpenAPI spec via `openapi-typescript`. Zod parsing the actual response body adds *runtime* protection against a contract drift (backend changed a field, frontend types are stale) that compile-time types alone can't catch — genuinely useful, but treated as a nice-to-have to add incrementally on the highest-risk endpoints (payment-adjacent or data-loss-risk ones — none of which exist in this app's MVP scope), not a blanket requirement on every `useQuery` call given the timeline.

## Client-side and backend validation are expected to duplicate rules — that's not a mistake

`CreateRecipeValidator` (FluentValidation, see [backend-architecture.md](../architecture/backend-architecture.md#example-a-complete-slice--featuresrecipescreaterecipecs)) and the Zod schema below both encode "ingredient ratios must sum to 1.0." This is intentional, standard defense-in-depth, not redundant work to eliminate:

- **Zod, client-side**: instant feedback with no round-trip, better UX.
- **FluentValidation, server-side**: the actual security/correctness boundary — the client can be bypassed entirely (direct API call, modified request), so the server never trusts client-side validation alone.

No shared-schema codegen between the two (e.g. generating Zod from FluentValidation or vice versa) for this project — it's a real technique, but it's added tooling complexity for an 8-10 week MVP with a two-person team. Revisit only if the rule set grows large enough that keeping both sides in sync by hand becomes a real, recurring pain point.

## Example: mirrors the backend's `CreateRecipeValidator`

```typescript
// features/recipes/schemas/createRecipeSchema.ts
import { z } from 'zod';

export const recipeIngredientSchema = z.object({
  paintId: z.number().int().positive(),
  ratio: z.number().min(0).max(1),
  order: z.number().int().min(0),
});

export const createRecipeSchema = z.object({
  name: z.string().min(1, 'Name is required').max(128),  // PaintRecipes.Name NVARCHAR(128)
  description: z.string().max(1024).optional(),       // PaintRecipes.Description NVARCHAR(1024)
  ingredients: z.array(recipeIngredientSchema).min(1, 'Add at least one paint'),
}).refine(
  (data) => Math.abs(data.ingredients.reduce((sum, i) => sum + i.ratio, 0) - 1.0) < 0.001,
  { message: 'Ingredient ratios must sum to 1.0', path: ['ingredients'] },
);

export type CreateRecipeFormValues = z.infer<typeof createRecipeSchema>;
```

`CreateRecipeFormValues` (the inferred type) is what React Hook Form's `useForm<T>()` is generic over — see the full form wiring, including the dynamic ingredients field array, in [forms-strategy.md](forms-strategy.md).

## Example: profile photo upload — mirrors the backend's file validation

```typescript
// features/account/schemas/avatarUploadSchema.ts
import { z } from 'zod';

const ALLOWED_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
const MIN_BYTES = 1024;
const MAX_BYTES = 5 * 1024 * 1024;

export const avatarUploadSchema = z.object({
  file: z
    .instanceof(File)
    .refine((f) => f.size >= MIN_BYTES && f.size <= MAX_BYTES, 'Photo must be between 1KB and 5MB.')
    .refine((f) => ALLOWED_TYPES.includes(f.type), 'Photo must be a JPEG, PNG, or WebP image.'),
});
```

Same "duplicate rules on both sides" reasoning as everywhere else in this doc: file size and declared MIME type are both readable client-side before the upload even starts, so this schema gives instant feedback — but per [user-avatar-storage.md](../architecture/user-avatar-storage.md#validation-limits--chosen-deliberately-not-defaults), the backend is the real boundary here, since a client-supplied `file.type` is exactly as spoofable as any other client metadata; the backend re-validates by sniffing actual file content, not by trusting this check. The 200×200 minimum-dimension rule isn't practical to duplicate here without reading the image into a canvas first (an optional nice-to-have, not required) — the backend's rejection message covers it either way.

## Example: manual paint entry (Existences)

```typescript
// features/scanner/schemas/manualCodeSchema.ts
import { z } from 'zod';

export const manualCodeSchema = z.object({
  brandId: z.number().int().positive({ error: 'Pick a brand' }),
  code: z.string().trim().min(1, 'Type the code printed on the pot').max(32),   // Paints.BrandCode NVARCHAR(32)
});
```

The server normalizes the code (case, spaces, dots and dashes ignored), so the client doesn't try to. A typed barcode is validated on the server too (check digit), since that's where normalization lives — see [existences.md](../architecture/existences.md).

## Package versions

```json
{
  "zod": "^4.4.0"
}
```

Zod 4 specifically — a full rewrite over Zod 3 with meaningfully faster type inference and smaller bundle size; no reason to pin to 3.x for a from-scratch project. React Hook Form's own versions are pinned in [forms-strategy.md](forms-strategy.md).

## Sources

[Zod 4 release notes](https://zod.dev/v4).
