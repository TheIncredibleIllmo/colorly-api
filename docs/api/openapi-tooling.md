# OpenAPI Tooling: Scalar (replacing Swagger UI)

Resolves pendings #8 ("Alternative to swagger").

## Choice: Scalar

`Scalar.AspNetCore` replaces Swashbuckle's Swagger UI as the interactive API documentation surface. This is also the direction Microsoft itself has moved — new ASP.NET Core 9+ templates ship `Microsoft.AspNetCore.OpenApi` for spec *generation* and no longer bundle Swashbuckle's UI by default; Scalar is the community/first-party-adjacent UI most commonly paired with it now.

Why Scalar over the alternative considered (NSwag):
- Near drop-in for a Minimal API project — a few lines in `Program.cs`, no separate build step.
- Actively maintained, modern UI (search, dark mode, "try it" console) that reads better for the recipe/paint-matching schemas than the older Swashbuckle-style page.
- NSwag remains a reasonable choice if the project ever needs generated typed clients (TS/C#) from the spec, but the frontend already gets typing another way — see below — so that NSwag feature isn't needed here.

## Setup

```csharp
// Program.cs
builder.Services.AddOpenApi("v1"); // Microsoft.AspNetCore.OpenApi — generates the spec, named to match the API version below

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                 // serves /openapi/v1.json
    app.MapScalarApiReference();      // serves /scalar — the interactive UI
}
```

**Two different "v1"s, worth not conflating**: `/openapi/v1.json`'s `v1` is `Microsoft.AspNetCore.OpenApi`'s own *document* name (the string passed to `AddOpenApi(...)`) — it existed before API versioning did, and by itself says nothing about the URLs inside the document. The API version in every route (`/api/v1/paints`, via `Asp.Versioning.Http` — see [backend-architecture.md](../architecture/backend-architecture.md#api-versioning-url-segment-via-aspversioninghttp)) is a separate concern that happens to share the same value today because there's only one of each. They stay in sync automatically once `AddApiExplorer`'s `GroupNameFormat`/`SubstituteApiVersionInUrl` (also in that section) are wired up — a future `v2` API version gets its own `AddOpenApi("v2")` document and its own `/openapi/v2.json`, rather than one document trying to describe two API versions' worth of routes at once.

> **Current implementation:** both are mapped in Development only. Scalar's **Authorize** button signs in against the dev tenant through the `colorlyb-api-docs-dev` registration.

In non-development environments, `/openapi/v1.json` is still exposed behind the same auth as the rest of the API (see [../auth/authentication-strategy.md](../auth/authentication-strategy.md)) so internal tooling and the frontend's typed-client generation step can still reach it, while `/scalar` itself is gated to internal use (dev and prod behind auth) — no need to expose an interactive "try it" console publicly in production.

## Frontend typing

The API reads and writes JSON numbers strictly (`JsonNumberHandling.Strict` in `Program.cs`): with the Web defaults, which also accept `"12"` for 12, every integer in the document was "integer or string" and so `number | string` in the generated TypeScript. In `colorlyb-web`, `npm run api:types` regenerates `src/lib/api-types.ts` from the running API (2026-12-18).

Rather than NSwag-generated C#/TS clients, the Next.js frontend generates its TypeScript types directly from the same `/openapi/v1.json` using `openapi-typescript` as a build-time dev-dependency script — keeps the type source-of-truth as the OpenAPI spec without adding a second full client-generation toolchain.

## Where the spec itself lives

The full endpoint/schema contract is documented in [api-contract.md](api-contract.md) — that file's YAML is authored by hand today (planning phase) and becomes the generated output of `Microsoft.AspNetCore.OpenApi` once the Minimal API endpoints exist; keep them in sync until generation takes over.

## Should Minimal API endpoints declare explicit typed schemas?

Resolves the "advice on whether to implement the minimal API schema" question directly: **yes, every endpoint should declare its schema explicitly — don't rely on Minimal APIs' default inference.**

Minimal APIs run fine without any annotation — `Results.Ok(someObject)` compiles and works — but the OpenAPI spec generated from an un-annotated endpoint either omits the response shape or infers it unreliably from a loosely-typed return. That spec is the direct input to two things that break quietly if it's wrong: the Scalar docs UI above, and the frontend's `openapi-typescript`-generated TS types ([api-contract.md](api-contract.md)). A vague schema there doesn't just make the docs uglier — it means the frontend gets `any`-typed API calls with no compile-time safety, which defeats the entire point of generating types from the spec.

The cost of doing this properly is close to zero here specifically because every use case already returns a well-defined DTO from its handler ([../architecture/backend-architecture.md](../architecture/backend-architecture.md)) — the type isn't new work, it's already sitting there:

```csharp
app.MapPost("/paints/match-color", async (MatchColorQuery query, IValidator<MatchColorQuery> validator, IDbConnection db, CancellationToken ct) => // relative — see backend-architecture.md ("API versioning")
        await validator.ProblemIfInvalidAsync(query, ct) ?? (await MatchColorHandler.Handle(query, db, ct)).ToHttpResult())
    .WithName("MatchColor")
    .WithTags("Paints")
    .Produces<IReadOnlyList<PaintMatchDto>>(StatusCodes.Status200OK)
    .ProducesValidationProblem(StatusCodes.Status400BadRequest)
    .WithOpenApi();
```

Rules to apply consistently:
- Every endpoint declares `.Produces<T>()` for its success response (or uses `TypedResults`, which infers this automatically) **plus** every realistic error status it can actually return — an endpoint that can 404 but doesn't declare `Produces<ProblemDetails>(404)` is an incomplete contract that surprises the frontend at runtime instead of at type-check time.
- Request DTOs carry validation constraints (data annotations, or a FluentValidation validator, run by the endpoint before its handler) so the constraint shows up *in the generated schema* — not just as an undocumented runtime 400.
- `.WithName()` on every endpoint. `openapi-typescript` keys generated function names off the OpenAPI `operationId`; an unnamed endpoint gets an auto-generated one that can change if route registration order changes, silently renaming generated frontend functions.

What not to over-invest in: once these annotations exist and `Microsoft.AspNetCore.OpenApi` is generating the real spec, stop hand-maintaining [api-contract.md](api-contract.md)'s YAML in parallel — that file's job during the planning phase was to pin down the contract before any code existed; past that point the generated `/openapi/v1.json` is the single source of truth and the hand-written file becomes a stale copy if kept up by hand.

## API contract drift detection (cross-repo)

Now that frontend and backend are [two independently-deployed repos](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo), a backend change to `/openapi/v1.json` doesn't automatically make the frontend's generated `lib/api-types.ts` stale *visibly* — the two repos deploy on their own schedules, so nothing forces a regeneration. No contract-testing tool (Pact, etc.) for this — that's real infrastructure for a problem `openapi-typescript` mostly already solves; the missing piece is just making it a **CI gate instead of a manual step**:

```yaml
# colorlyb-web's azure-pipelines.yml — new step in the E2E stage,
# which already runs after the api repo's DeployDev succeeds (see devops/ci-cd-strategy.md)
- script: |
    npx openapi-typescript https://colorlyb-api-dev.azurewebsites.net/openapi/v1.json -o /tmp/api-types.ts
    diff /tmp/api-types.ts src/lib/api-types.ts
  displayName: 'Check for API contract drift'
  # A non-zero diff means the checked-in types are stale relative to the deployed API —
  # fail loudly here, not as a confusing runtime type mismatch discovered later.
```

This reuses the exact `resources.pipelines` trigger on the api CD pipeline's dev deploy ([ci-cd-strategy.md](../devops/ci-cd-strategy.md#example-colorlyb-web--azure-pipelinescdyml-merge-to-main)) that already wires up Playwright E2E — a backend change that alters the contract fails this diff check the same run it would trigger E2E, before E2E even gets a chance to fail confusingly on a type mismatch it can't explain.
