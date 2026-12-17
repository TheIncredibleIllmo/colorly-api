# Forms: React Hook Form

Was folded into [validation-strategy.md](validation-strategy.md) as a supporting detail; broken out into its own file now that it's a settled, independent decision worth documenting on its own terms — form *state* (React Hook Form) and schema *validation* (Zod) are two different concerns that happen to compose together, not one decision.

## Decision: React Hook Form for all form state

Every form that mutates data — create/edit recipe, admin create/edit paint, assign a role — uses React Hook Form for field state, submission, and error display. Not a new choice: this reaffirms and details what [validation-strategy.md](validation-strategy.md) already assumed a resolver for.

Why React Hook Form specifically (PrimeReact, the current component library — see [ui-styling-strategy.md](ui-styling-strategy.md) — has no opinion on form state management the way shadcn's `<Form>` did, so this choice stands on its own merits, not "it's what the component library expects"):

- **Uncontrolled by default** — fields register via a ref, not a controlled `value`/`onChange` pair re-rendering the whole form on every keystroke. Matters concretely for the Create Recipe form: it has a dynamic, unbounded list of ingredient rows, and a controlled implementation re-renders every row on every field's keystroke anywhere in the form.
- **`useFieldArray`** — the actual reason RHF was picked over "just `useState` a form object": recipe ingredients are an add/remove/reorder list, which is exactly what `useFieldArray` is for, and hand-rolling that on top of plain `useState` means reimplementing part of what RHF already does correctly (stable keys across reorders, in particular).
- **`zodResolver`** — validation stays entirely in the Zod schema (see [validation-strategy.md](validation-strategy.md)); React Hook Form never duplicates a validation rule, it only asks the resolver "is this valid" and hands the resulting error back through `fieldState.error` for the field to render (see the `p-error` convention below).

## Full example: Create Recipe form with a dynamic ingredient list

```typescript
// features/recipes/components/CreateRecipeForm.tsx
import { useForm, useFieldArray, Controller } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { classNames } from 'primereact/utils';
import { createRecipeSchema, type CreateRecipeFormValues } from '../schemas/createRecipeSchema';
import { useCreateRecipe } from '../api/useCreateRecipe'; // TanStack Query mutation — see state-management-strategy.md
import { Button } from 'primereact/button';
import { InputText } from 'primereact/inputtext';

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
    <form onSubmit={onSubmit} className="flex flex-column gap-4">
      <Controller
        control={form.control}
        name="name"
        render={({ field, fieldState }) => (
          <div className="flex flex-column gap-1">
            <label htmlFor={field.name} className={classNames({ 'p-error': fieldState.invalid })}>Recipe name</label>
            <InputText id={field.name} {...field} className={classNames({ 'p-invalid': fieldState.invalid })} />
            {fieldState.error && <small className="p-error">{fieldState.error.message}</small>}
            {/* renders whatever createRecipeSchema rejected, e.g. "Name is required" */}
          </div>
        )}
      />

      {fields.map((field, index) => (
        <div key={field.id} className="flex gap-2 align-items-center">
          <Controller
            control={form.control}
            name={`ingredients.${index}.ratio`}
            render={({ field, fieldState }) => (
              <InputText
                type="number" step="0.01" {...field}
                className={classNames({ 'p-invalid': fieldState.invalid })}
              />
            )}
          />
          <Button type="button" text onClick={() => remove(index)}>Remove</Button>
        </div>
      ))}
      {/* the schema's cross-field .refine() (ratios sum to 1.0) surfaces on the "ingredients" path —
          rendered once, near the Add button, not per-row */}
      {form.formState.errors.ingredients?.root && (
        <small className="p-error">{form.formState.errors.ingredients.root.message}</small>
      )}

      <Button type="button" outlined onClick={() => append({ paintId: 0, ratio: 0, order: fields.length })}>
        Add paint
      </Button>

      <Button type="submit" loading={createRecipe.isPending}>Save recipe</Button>
    </form>
  );
}
```

Submission hands off to `useCreateRecipe()` — a plain TanStack Query `useMutation`, per [state-management-strategy.md](state-management-strategy.md). React Hook Form's job ends at "here is a validated `CreateRecipeFormValues` object"; it has no opinion about what happens to it next.

## Error display convention

Every field is wrapped in a `Controller`, whose `render` prop hands back both `field` (value/onChange/ref, spread onto the PrimeReact input) and `fieldState` (per-field validation state) — no manual `errors.name?.message` plumbing, since `fieldState.error` already carries exactly this field's Zod rejection. The convention is always the same pair of classes: `p-invalid` on the input itself (red border), `p-error` on the label and the `<small>` error text below it (red text) — both PrimeReact theme classes, not custom CSS. The one exception is a schema-level `.refine()` (like the ratio-sum check), which doesn't belong to a single field, so it's read explicitly off `form.formState.errors.ingredients?.root?.message` and rendered once, near the relevant UI, as shown above.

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
