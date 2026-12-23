# Workflow: Shopping list and low stock

A private list of paints to buy. It fills in three ways and empties into Existences.

```mermaid
flowchart LR
  A[Paint details: Add to shopping list] --> L[Shopping list]
  B[Existences: Running low] --> L
  C[Recipe: Add missing paints] --> L
  L -->|Bought| E[Existences, with the pots added]
```

| Action | Route | What happens |
|---|---|---|
| Add, or change how many | `PUT /users/me/shopping-list/{paintId}?quantity=` | One line per paint. Adding it again without a quantity keeps the count |
| Running low | `PUT /users/me/inventory/{paintId}/low?isLow=true` | Marks the paint and adds it to the list. If the list is full, only the mark is saved |
| From recipes | `POST /users/me/shopping-list/from-recipes?recipeId=` | Adds the paints you don't own, for one recipe or for all |
| Bought | `POST /users/me/shopping-list/{paintId}/bought` | Takes the paint off the list, adds its pots to Existences and clears "running low", all or nothing |
| Remove | `DELETE /users/me/shopping-list/{paintId}` | A paint that is not there is fine |

The list is sorted by brand and code, the order of a shop's rack. It holds at most 500 paints (`PersonalLimits`).
