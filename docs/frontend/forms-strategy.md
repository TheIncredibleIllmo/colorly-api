# Forms: React Hook Form

Was folded into [validation-strategy.md](validation-strategy.md) as a supporting detail; broken out into its own file now that it's a settled, independent decision worth documenting on its own terms — form *state* (React Hook Form) and schema *validation* (Zod) are two different concerns that happen to compose together, not one decision.

## Decision: React Hook Form for all form state

Every form that mutates data — create/edit recipe, admin create/edit paint, assign a role — uses React Hook Form for field state, submission, and error display. Not a new choice: this reaffirms and details what [validation-strategy.md](validation-strategy.md) already assumed a resolver for.

Why React Hook Form specifically (shadcn/ui, the component library — see [ui-styling-strategy.md](ui-styling-strategy.md) — documents its `Field` components with React Hook Form, but the choice stands on its own merits):

- **Uncontrolled by default** — fields register via a ref, not a controlled `value`/`onChange` pair re-rendering the whole form on every keystroke. Matters concretely for the Create Recipe form: it has a dynamic, unbounded list of ingredient rows, and a controlled implementation re-renders every row on every field's keystroke anywhere in the form.
- **`useFieldArray`** — the actual reason RHF was picked over "just `useState` a form object": recipe ingredients are an add/remove/reorder list, which is exactly what `useFieldArray` is for, and hand-rolling that on top of plain `useState` means reimplementing part of what RHF already does correctly (stable keys across reorders, in particular).
- **`zodResolver`** — validation stays entirely in the Zod schema (see [validation-strategy.md](validation-strategy.md)); React Hook Form never duplicates a validation rule, it only asks the resolver "is this valid" and hands the resulting error back through `fieldState.error` for the field to render (see the error display convention below).

## Full example: Create Recipe form with a dynamic ingredient list

```typescript
// features/recipes/components/CreateRecipeForm.tsx
'use client';

import { zodResolver } from '@hookform/resolvers/zod';
import { LoaderCircleIcon, PlusIcon, Trash2Icon } from 'lucide-react';
import { Controller, useFieldArray, useForm } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Field, FieldError, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCreateRecipe } from '../api/useCreateRecipe'; // TanStack Query mutation — see state-management-strategy.md
import { createRecipeSchema, type CreateRecipeFormValues } from '../schemas/createRecipeSchema';

export function CreateRecipeForm() {
  const form = useForm<CreateRecipeFormValues>({
    resolver: zodResolver(createRecipeSchema),
    defaultValues: { name: '', ingredients: [] },
  });

  const { fields, append, remove } = useFieldArray({
    control: form.control,
    name: 'ingredients',
  });

  const createRecipe = useCreateRecipe();

  const onSubmit = form.handleSubmit((values) => createRecipe.mutate(values));

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <Controller
        control={form.control}
        name="name"
        render={({ field, fieldState }) => (
          <Field data-invalid={fieldState.invalid}>
            <FieldLabel htmlFor={field.name}>Recipe name</FieldLabel>
            <Input id={field.name} {...field} aria-invalid={fieldState.invalid} />
            {/* renders whatever createRecipeSchema rejected, e.g. "Name is required" */}
            {fieldState.invalid && <FieldError errors={[fieldState.error]} />}
          </Field>
        )}
      />

      {fields.map((row, index) => (
        <div key={row.id} className="flex items-center gap-2">
          <Controller
            control={form.control}
            name={`ingredients.${index}.ratio`}
            render={({ field, fieldState }) => (
              <Input type="number" step="0.01" {...field} aria-invalid={fieldState.invalid} />
            )}
          />
          <Button type="button" variant="ghost" size="icon" aria-label="Remove" onClick={() => remove(index)}>
            <Trash2Icon />
          </Button>
        </div>
      ))}
      {/* the schema's cross-field .refine() (ratios sum to 1.0) surfaces on the "ingredients" path —
          rendered once, near the Add button, not per-row */}
      {form.formState.errors.ingredients?.root && (
        <FieldError>{form.formState.errors.ingredients.root.message}</FieldError>
      )}

      <Button type="button" variant="outline" onClick={() => append({ paintId: 0, ratio: 0, order: fields.length })}>
        <PlusIcon data-icon="inline-start" />
        Add paint
      </Button>

      <Button type="submit" disabled={createRecipe.isPending}>
        {createRecipe.isPending && <LoaderCircleIcon data-icon="inline-start" className="animate-spin" />}
        Save recipe
      </Button>
    </form>
  );
}
```

Submission hands off to `useCreateRecipe()` — a plain TanStack Query `useMutation`, per [state-management-strategy.md](state-management-strategy.md). React Hook Form's job ends at "here is a validated `CreateRecipeFormValues` object"; it has no opinion about what happens to it next.

## Error display convention

Every field is wrapped in a `Controller`, whose `render` prop hands back both `field` (value/onChange/ref, spread onto the shadcn input) and `fieldState` (per-field validation state) — no manual `errors.name?.message` plumbing, since `fieldState.error` already carries exactly this field's Zod rejection. The convention is always the same: the field sits in shadcn's `Field` with `data-invalid` (the label turns `destructive`), the control gets `aria-invalid` (red border and ring, from the component's own `aria-invalid:` styles, which screen readers also announce), and `FieldError` below it shows the message. No custom CSS. The one exception is a schema-level `.refine()` (like the ratio-sum check), which doesn't belong to a single field, so it's read explicitly off `form.formState.errors.ingredients?.root?.message` and rendered once, near the relevant UI, as shown above.

## What doesn't use React Hook Form

Non-mutating, non-validated inputs — the paint search box, the brand filter dropdown — stay plain controlled `useState` (or read straight from a TanStack Query hook's params). React Hook Form is for forms with real validation and a submit action, not a blanket replacement for `useState` on every input in the app.

## Package versions

```json
{
  "react-hook-form": "^7.53.0",
  "@hookform/resolvers": "^3.9.0"
}
```

Same versions already listed in [validation-strategy.md](validation-strategy.md) — kept in sync between the two files since they're installed together; this is the canonical location for them now.
