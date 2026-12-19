# Claude Code Setup for This Project

Resolves pendings #18 ("Claude Skills, prompts, agents, checkpoints, code rules, memory, hooks and mcp connections needs to be defined"). This is a plan — concrete file paths and content are specified below so they can be scaffolded directly once implementation starts; nothing here is speculative about *what* to build, only *when* (most of it needs actual backend/frontend code to hook into).

> **Status (2026-12-18).** `colorlyb-api/.claude/` now has: the rules `csharp-dotnet10.md`, `api-design.md`, `data-access.md` and `testing.md`; the skills `new-migration`, `new-slice` and `new-repeatable-sproc`; the agents `cqrs-reviewer`, `sql-migration-reviewer` and `dotnet-modernization-reviewer`; the commands `/seed-paints` and `/verify-stack`; and the hooks protected-main, pre-commit build and format check (`scripts/build.sh`), and the migration rollback reminder. `Directory.Build.props` exists. `colorlyb-web/.claude/` (2026-12-18) has the rules `typescript-react.md` and `feature-folders.md`, the skills `new-feature` and `new-i18n-key`, the `nextjs-boundary-reviewer` agent, and the hooks protect-main and pre-commit (lint, type check, unit tests). **Still to build:** the web skill `run-e2e` (no Playwright tests yet), `/verify-stack` for web, `/check-pendings` (belongs to the planning folder), the `.mcp.json` entries, and the agent that checks NetArchTest rules (NetArchTest is not set up, see [../testing/testing-strategy.md](../testing/testing-strategy.md)).

**Two repos, two `.claude/` folders.** Since [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo) splits the project into `colorlyb-api` and `colorlyb-web`, every repo-scoped mechanism below (`CLAUDE.md`, `.claude/rules/`, `.claude/skills/`, `.claude/agents/`, `.claude/settings.json` hooks) exists once per repo, not once for the whole project — `.claude/` config in one repo has no visibility into the other. Each table below notes which repo it belongs to. What's *not* repo-scoped — MCP connections, the auto-memory system — is called out explicitly where that applies.

### Parent folder `.claude/` — what exists today and what to do with it

Scanned state of the planning folder (`color/`), as of 2026-10-09:

| Path | Contents | Verdict |
|---|---|---|
| `color/.claude/settings.local.json` | Personal, auto-accumulated permission allowlist from ad-hoc doc work (Figma MCP port probing with `curl`/`lsof`, `npx shadcn` commands, `WebSearch`, `grep` over `docs/`) | Machine-specific and gitignored by nature. Applies **only** when Claude is launched from `color/`; it is never read from inside `colorlyb-api` or `-web`. Stale entries pruned on 2026-12-16; don't copy it into either app repo |
| `color/.vscode/mcp.json` | Figma MCP (`https://mcp.figma.com/mcp`) | Editor-level, belongs with the planning folder. `colorlyb-web/.vscode/mcp.json` also registers it for VS Code; Claude Code needs its own `.mcp.json` or `claude mcp add` |
| `color/.mcp.json` | **Not present** | No project-level MCP file at the planning-folder root. The shadcn MCP row below, if wanted, belongs in `colorlyb-web` |
| `color/.claude/settings.json`, `rules/`, `skills/`, `agents/`, `commands/`, `CLAUDE.md` | **None exist** | Nothing in the parent folder to migrate or remove; everything in this doc is still to be created, in the right repo |

**No conflict, but keep the boundary hard.** `CLAUDE.md` files are loaded by walking *up* from the launch directory, so a `color/CLAUDE.md` would be merged into every session started inside either app repo if the repos are cloned under `color/`. Settings, hooks, skills and agents are resolved from the launch directory's own `.claude/` (plus the user-level `~/.claude`), so a parent `.claude/` is not inherited by the children. Rules of thumb:

1. **Each app repo owns its own `.claude/`** and commits it (`settings.json`, `rules/`, `skills/`, `agents/`, `commands/`); only `settings.local.json` stays gitignored.
2. **Do not create `color/CLAUDE.md`** (or keep it to a one-line pointer to `docs/README.md`), because it would leak into both app sessions if they're nested under `color/`. Clone the app repos as siblings, outside this folder (see [../devops/ide-setup-macos.md](../devops/ide-setup-macos.md#cloning-two-repos-side-by-side)).
3. **The parent `.claude/` serves the docs/planning repo only** (`/check-pendings`, docs-editing permissions). Launch Claude from the repo you're changing.
4. Anything personal or cross-project goes in `~/.claude`, not in a repo's `.claude/`.

## Code rules → `CLAUDE.md`

Already scoped in [dev-environment-standards.md](../devops/dev-environment-standards.md#claudemd-files): one root `CLAUDE.md` **per repo**, not one shared file — `colorlyb-api/CLAUDE.md` (technology decision table + non-negotiable conventions: CQRS slice shape (no mediator), Dapper-not-EF, Flyway conventions, CPM mandatory) and `colorlyb-web/CLAUDE.md` (the frontend-equivalent table). Each file must also state the version baseline up front (api: `.NET 10 LTS / C# 14`; web: `Next.js 16 / React 19.2 / TypeScript strict`) and say that the matching `.claude/rules/` file holds the idiom detail. This is the foundation everything else below builds on within each repo — skills and agents should assume the assistant has already read that repo's `CLAUDE.md`.

## Directory-scoped rules (`.claude/rules/`)

Narrower than `CLAUDE.md`, which loads on every session regardless of what's being touched. A rule file loads into context only when Claude is working with files inside its scope, so a session touching only one part of a repo never pays for conventions it doesn't need:

| Rule file | Repo | Scoped to | Content |
|---|---|---|---|
| `csharp-dotnet10.md` | `api` | `**/*.cs`, `**/*.csproj`, `Directory.*.props` | Modern **.NET 10 (LTS) / C# 14** baseline, see [Stack currency](#stack-currency-net-10--c-14-and-the-web-stack) below |
| `api-design.md` | `api` | `Colorlyb.Api/Features/**/*.cs` | The one-file-per-use-case shape (Command/Validator/Handler/Endpoint, see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)), FluentValidation conventions, Result-pattern usage, `IEndpoint` registration, **handler conventions** (static `{UseCase}Handler` with `Handle(message, services..., ct)`; one handler per message; the endpoint runs `IValidator<T>` then calls the handler directly; no mediator or message-bus library; log message type names, never message bodies), `TypedResults` + `.WithName/.WithTags` + versioned route group, `CancellationToken` flowed from the endpoint |
| `data-access.md` | `api` | `**/Features/**/*.cs`, `database/**/*.sql` | Dapper only (no EF), parameterized queries always, stored procedures for ΔE/LAB math, `await using` for connections/readers, UTC-only timestamps (see [../database/schema.md](../database/schema.md)), Flyway naming |
| `testing.md` | `api` | `tests/**/*.cs` | `Colorlyb.Api.Tests` vs `Colorlyb.Api.IntegrationTests` split, Testcontainers-not-mocks rule, NetArchTest categories, `FakeTimeProvider` instead of real clocks, no `Task.Delay` in tests, see [../testing/testing-strategy.md](../testing/testing-strategy.md) |
| `typescript-react.md` | `web` | `src/**/*.{ts,tsx}` | `strict` TypeScript, Server Components by default, `"use client"` only at the leaf that needs state/effects/browser APIs, React 19.2 idioms (`use`, Actions/`useActionState`, `useOptimistic`, ref-as-prop, React Compiler assumptions), no `any`, Zod-inferred types as the single source of truth |
| `feature-folders.md` | `web` | `src/features/**`, `src/app/**` | Feature-folder shape from [colorlyb-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/folder-structure.md): `app/` is routing only, logic lives in `features/<domain>/{api,components,store}`, co-located tests, no top-level `hooks/`, locale-prefixed routes (`next-intl`), async `params`/`searchParams` (Next.js 16) |

The earlier draft held the web side back as "not pre-created empty". Reversed: the frontend stack (Next.js 16, React 19.2, Zod 4, TanStack Query v5) moves fast enough that the rules above carry real content from day one, and the two `web` files are the counterpart to the `api` repo's `csharp-dotnet10.md`. Rules live in each repo's own `.claude/rules/`; none are shared across repos.

Configured the same way as hooks below — via the `update-config` skill once these paths exist, not hand-maintained YAML.

## Stack currency: .NET 10 / C# 14 and the web stack

The rules, agents and skills above are only as good as the idioms they enforce. An assistant's default C# is typically a few language versions behind and its React/Next.js a major behind, so the rule files carry the current baseline explicitly. Review of this doc against the stack the docs propose (.NET 10 LTS, ASP.NET Core Minimal APIs, Dapper, Next.js 16, React 19, Zod 4, TanStack Query) found the original setup covered *project structure* well but said nothing about *language and framework currency*. That gap is what the new rule files, reviewers and the `/verify-stack` command close.

### `api` repo → `csharp-dotnet10.md` (target: `net10.0`, `<LangVersion>` left at default, which is C# 14)

| Area | Do (current) | Don't (stale) |
|---|---|---|
| C# 14 | `field`-backed properties (`public string Name { get; set => field = value.Trim(); }`); extension members (`extension(T source) { ... }` blocks) for new helpers; null-conditional assignment (`customer?.Order = ...`); first-class `Span<T>` conversions; unbound generics in `nameof`; lambda parameter modifiers without types (`(text, out result) => ...`) | Hand-written backing fields for simple validation/normalization; piles of `static` `this`-extension classes for new code (existing ones stay) |
| C# 12/13 baseline | Primary constructors for DI (already used in [../architecture/backend-architecture.md](../architecture/backend-architecture.md)); collection expressions (`[1, 2, 3]`, `[..a, ..b]`); `params` collections; `System.Threading.Lock` for locks; file-scoped namespaces; `required` members; `sealed` on concrete handlers/endpoints; `record` / `readonly record struct` for commands, queries, DTOs and `Error` | `lock (new object())`, block-scoped namespaces, hand-written constructors that only assign fields, `new List<T> { ... }` for literals |
| Nullability | `<Nullable>enable</Nullable>`; `ArgumentNullException.ThrowIfNull`; no `!` null-forgiving outside tests; `is not null` | Suppressing nullable warnings to compile |
| Async | `CancellationToken` on every async public method and flowed from the endpoint; `await using` for `IDbConnection`/readers; `Task.WhenAll` for independent work; `IAsyncEnumerable<T>` for streaming | `.Result` / `.Wait()` / `async void`; `ConfigureAwait(false)` ceremony in ASP.NET Core app code |
| Time and randomness | `TimeProvider` ([../architecture/backend-architecture.md](../architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly)) | `DateTime.Now/UtcNow` |
| ASP.NET Core 10 | Minimal APIs with `TypedResults` and `Results<..., ...>` return types; `IExceptionHandler` + `ProblemDetails` (RFC 9457); `AddOptions<T>().BindConfiguration().ValidateOnStart()`; built-in OpenAPI document generation (OpenAPI 3.1) feeding Scalar; `TypedResults.ServerSentEvents` if streaming is ever needed (SignalR stays the decision for background-job events) | Controllers; `IOptions` without validation; Swashbuckle. Do **not** mix the new built-in Minimal API validation (`AddValidation()`) with FluentValidation, because FluentValidation is the project's single validation mechanism |
| Source-generated infrastructure | `[GeneratedRegex]`, `[LoggerMessage]` (high-volume logs), `System.Text.Json` source generation (`JsonSerializerContext`) | Runtime-compiled `Regex`, string-interpolated log messages |
| Build hygiene | `Directory.Build.props`: `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`; `global.json` pins the 10.0 SDK; `.slnx` solution format (default for new solutions in the .NET 10 SDK); central package management (already required) | Per-project property copies; `.sln` for new solutions |
| Data | Dapper with parameterized SQL / stored procs, `CommandDefinition` carrying the `CancellationToken` | String-concatenated SQL; EF Core (decided against) |

### `web` repo → `typescript-react.md` and `feature-folders.md`

| Area | Do (current) | Don't (stale) |
|---|---|---|
| Next.js 16 | App Router; Server Components by default; `await params` / `await searchParams` (async in 15+); `proxy.ts` instead of the deprecated `middleware.ts` name; Cache Components / `"use cache"` where the docs adopt caching; Turbopack default | Pages Router; `getServerSideProps`; synchronous `params` access |
| React 19.2 | `use`, `useActionState`, `useOptimistic`, `ref` as a prop (no `forwardRef`), `<Context>` as provider, document metadata via Next's Metadata API; assume React Compiler: no reflexive `useMemo`/`useCallback` | `forwardRef`, `Context.Provider`, manual memoization everywhere, `useEffect` for data fetching |
| TypeScript | `strict`, `noUncheckedIndexedAccess`, `satisfies`, discriminated unions, types inferred from Zod (`z.infer`) | `any`, `as` casts to silence errors, duplicated hand-written types next to schemas |
| Zod 4 | Top-level string formats (`z.email()`, `z.uuid()`), `z.treeifyError`, unified `error` param, `z.toJSONSchema` where useful | Zod 3-only APIs (`.email()` chains on `z.string()`, `message:` param, `.format()`/`.flatten()`) |
| TanStack Query v5 | Object-form `useQuery({ queryKey, queryFn })`, `isPending`, `gcTime`, `queryOptions()` helper, `useSuspenseQuery` where Suspense is used | v4 positional args, `cacheTime`, `isLoading` for first load |
| Testing | Vitest + Testing Library `userEvent`, MSW for network, Playwright for e2e | Jest config, `fireEvent` for user interactions |

**Rule for both repos:** before writing against a library whose API changed in the last year, resolve its current docs through the **Context7** MCP (see [MCP connections](#mcp-connections)) instead of relying on recall. The versions pinned in `Directory.Packages.props` and `package.json` are authoritative.

### Discrepancies found in the wider docs (outside this folder, not yet changed)

These were noticed while checking currency; the other doc owners should decide:

| Where | Issue | Suggested follow-up |
|---|---|---|
| [../devops/dev-environment-standards.md](../devops/dev-environment-standards.md) CPM example | ~~`MediatR 12.4.1`~~ **Resolved:** replaced by Wolverine, then (2026-12-18) by no mediator at all — decision in [../architecture/backend-architecture.md](../architecture/backend-architecture.md#decision-no-mediator-endpoints-call-their-handlers-2026-12-18) | None |
| Same file, test packages | `xunit 2.9.2`. xUnit v3 is the current line (`xunit.v3`, Microsoft Testing Platform runner) | Move to xunit.v3 unless a dependency blocks it; also confirm the Moq version is a post-SponsorLink release (4.20.2+) or switch to NSubstitute |
| [../architecture/caching-strategy.md](../architecture/caching-strategy.md) | `HybridCache` (`Microsoft.Extensions.Caching.Hybrid`) behind `ICatalogCache`: in-memory L1 now, Redis L2 later; HTTP `ETag` on catalog reads. Catalog only, never per-user data | Keep new cached reads going through `ICatalogCache`, or record why not |

## Skills (`.claude/skills/`)

Project-specific, repeatable workflows worth packaging once the corresponding code exists:

| Skill | Repo | Purpose | Depends on |
|---|---|---|---|
| `new-migration` | `api` | Scaffold a paired versioned Flyway migration (+ rollback stub) with the correct `V{n}__` naming and next available version number | [../database/migration-strategy.md](../database/migration-strategy.md) |
| `new-slice` | `api` | Scaffold a single-file vertical slice (`Features/{Area}/{UseCase}.cs`: Command/Query + FluentValidation validator + Handler + `IEndpoint`) + its mirrored test in `Colorlyb.Api.Tests`, following the "one use case, one file" pattern in [../architecture/backend-architecture.md](../architecture/backend-architecture.md) | Backend project existing |
| `new-repeatable-sproc` | `api` | Scaffold an `R__sp_*.sql` file with the standard header/comment convention | migration-strategy.md |
| `new-feature` | `web` | Scaffold `src/features/<domain>/{api,components,store}` with a TanStack Query hook, a Zod schema + inferred type, a component, and co-located Vitest tests, per [colorlyb-web/docs/folder-structure.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/folder-structure.md) | Web project existing |
| `new-i18n-key` | `web` | Add a key to **both** `messages/en.json` and `messages/es.json` (fails if one is missing), per [colorlyb-web/docs/i18n/localization-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/i18n/localization-strategy.md) | Web project existing |
| `run-e2e` | `web` | Start the api repo's Aspire AppHost (sibling checkout — see [../devops/ide-setup-macos.md](../devops/ide-setup-macos.md#cloning-two-repos-side-by-side)), wait for health, run the Playwright suite from this repo's `e2e/`, tear down | [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md), [../testing/testing-strategy.md](../testing/testing-strategy.md) |

`run-e2e` is the one skill that reaches across the repo boundary — it lives in `web` (where `e2e/` and Playwright's config actually are, per [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-layout)) but has to start the `api` repo's AppHost first, which only works if both repos are cloned as siblings. Every other skill stays within its own repo. Each is a thin wrapper around a repeatable manual task the team would otherwise redo by hand every time — don't build one for a task that only happens once.

## Agents (`.claude/agents/`)

Custom subagents narrower than the general-purpose ones, for review tasks specific to this project's risk areas:

| Agent | Repo | Purpose |
|---|---|---|
| `sql-migration-reviewer` | `api` | Reviews a new Flyway migration or repeatable stored procedure for: correct versioned-vs-repeatable placement, missing rollback script, ΔE/LAB math correctness, index impact on `Paints` — see [../observability/database-telemetry.md](../observability/database-telemetry.md) for what a regression looks like |
| `cqrs-reviewer` | `api` | Reviews a new slice for: business logic leaking into the Minimal API endpoint instead of the handler, handlers that are not static `*Handler` classes or that return something other than `Result`/`Result<T>`, a second handler for an existing message, validation done by hand in a handler instead of an `AbstractValidator` that the endpoint runs, a handler calling another slice's handler, code creeping into `Common/` that only one slice actually uses, and repository-abstraction-too-early per the rule in that repo's `CLAUDE.md` and [../architecture/backend-architecture.md](../architecture/backend-architecture.md) |

| `dotnet-modernization-reviewer` | `api` | Reviews a diff against the `csharp-dotnet10.md` rule: legacy patterns that have a current replacement (see the stack-currency table below), nullable-annotation gaps, missing `CancellationToken`, `DateTime.UtcNow` instead of `TimeProvider`, `async void`, blocking on tasks, unsealed classes that should be `sealed` |
| `nextjs-boundary-reviewer` | `web` | Reviews a diff for Server/Client Component boundary mistakes (`"use client"` too high in the tree, secrets or server-only imports reaching the client bundle, `NEXT_PUBLIC_` misuse), server state kept in Zustand instead of TanStack Query, un-awaited `params`/`searchParams`, and direct `fetch` instead of the feature's `api/` hook, per [colorlyb-web/docs/state-management-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/state-management-strategy.md) |

The first two are narrower, higher-precision versions of the general code-review flow — worth the setup cost only because stored-procedure correctness and vertical-slice-boundary discipline (keeping `Common/` genuinely minimal) are the two places this codebase is most likely to drift. The two modernization/boundary reviewers exist because "stale idioms from training data" (old C#, pre-App-Router React) is the likeliest drift when an assistant writes against fast-moving stacks; they're cheap to run on every PR.

## Prompts / slash commands (`.claude/commands/`)

- `/seed-paints` (`api` repo) — reruns the paint catalog seeding workflow ([../../workflows/database-seeding.md](../workflows/database-seeding.md)) against local dev.
- `/verify-stack` (both app repos, one copy each) — checks the installed SDK/package versions against the versions the docs pin (`global.json` + `Directory.Packages.props` in `api`; `package.json` in `web`), and lists dependencies whose Context7 docs have a newer major than the pinned one.
- `/check-pendings` — scans [general/pendings.md](../general/pendings.md) against the docs tree. This one belongs to **this docs/planning repo**, not either app repo — it reads and reasons about `docs/` and `general/`, which don't live in `colorlyb-api` or `colorlyb-web` at all, so there's no app-repo `.claude/commands/` it could meaningfully sit in.

## Hooks (`.claude/settings.json`)

| Hook | Repo | Trigger | Action |
|---|---|---|---|
| Pre-commit (api) | `api` | `PreToolUse` on `git commit` | Run `dotnet format --verify-no-changes`; block the commit on failure rather than relying on CI to catch a formatting drift after the fact |
| Pre-commit (web) | `web` | `PreToolUse` on `git commit` | Run the frontend linter (`npm run lint`); same fail-fast reasoning as the api repo's hook, just a separate config since it's a separate repo |
| Build gate (api) | `api` | `PreToolUse` on `git commit` | `dotnet build -warnaserror` alongside the format check, so analyzer and nullable warnings fail fast (`TreatWarningsAsErrors` is also set in `Directory.Build.props`) |
| Typecheck (web) | `web` | `PreToolUse` on `git commit` | `npm run typecheck` (`tsc --noEmit`) and `npm run test -- --related`; lint alone doesn't catch type errors |
| Protected main (both) | `api`, `web` | `PreToolUse` on `git commit` / `git push` | Block `git commit` while on `main` and any `git push` targeting `main`; work happens on a branch and goes through a PR. The GitHub ruleset is the real enforcement ([../devops/branch-protection-and-approvals.md](../devops/branch-protection-and-approvals.md)); this hook just stops the mistake before it happens |
| Post-migration-write | `api` | `PostToolUse` on Write/Edit under `database/migrations/**` | Reminder/lint check that a new versioned migration has a corresponding rollback script, per the rule in [../database/migration-strategy.md](../database/migration-strategy.md) |

Configure via the `update-config` skill once these paths exist, once per repo — hooks are the harness's job, not something to hand-roll in `CLAUDE.md` prose (automated behaviors need actual hook config, not just a written convention).

## Memory

Use the standard auto-memory system (already active in this environment) for exactly the things that decay or aren't derivable from the repo itself:
- **Decisions with a "why"** that isn't obvious from code — e.g. "chose Entra External ID over Keycloak because team didn't want to operate a container" — most of these are already captured as prose in the docs this session produced, so memory should mostly hold *newer* decisions made after this point, not duplicate what's already written down.
- **Feedback** on how this user likes to work — e.g. if a future session gets corrected on doc structure, tone, or which technology choices to revisit.
- Do **not** duplicate architecture/schema/convention details already in `docs/` — memory is for what isn't derivable by reading the repo, per the standard memory-system rule.

## MCP connections

Most candidates below need real provisioned infrastructure to be worth connecting — an MCP pointed at nothing yet is just dead config. **Context7 is the one exception**: it has no dependency on this project's own infra existing, so it's useful immediately, including for the rest of this documentation phase.

| MCP server | Use |
|---|---|
| **Context7** (register in both app repos) | Fetches up-to-date, version-specific documentation and usage examples for a library directly into context — reduces the risk of generating code against a stale or hallucinated API for the fast-moving frontend dependencies this project pins (Next.js 16, TanStack Query, Zod 4, NextStep, etc. — see [colorlyb-web/docs/](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs)). Useful now, not gated on implementation starting — it's the same "verify the library's current API/version before writing it down" step already done manually via web search for choices like Next.js 16, Zod 4, and the onborda→NextStep swap in the frontend docs. |
| **shadcn MCP** (useful again) | shadcn/ui is the component library again (since 2026-12-18, see [ui-styling-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/ui-styling-strategy.md)). Register it for `colorlyb-web` with `npx shadcn@latest mcp init --client claude`, so components and blocks can be browsed and added from the session. It is optional: `npx shadcn@latest add <name>` does the same from a shell. |
| **Chrome DevTools MCP** | Drives and inspects a *real* Chrome instance — performance traces, Core Web Vitals, console/network errors, live DOM inspection. Distinct from the Playwright MCP row below: this is for debugging/profiling an already-running page (relevant to the Lighthouse audit in the MVP doc's Phase 4, and to the camera color-match flow's real `getUserMedia` behavior, which Playwright's synthetic video track — see [../testing/testing-strategy.md](../testing/testing-strategy.md) — doesn't exercise), not for driving scripted end-to-end interactions. |
| Azure MCP server | Query/inspect provisioned Azure resources directly (SQL, Service Bus, App Service) without switching to the Azure CLI or portal |
| **GitHub MCP server** | Read/comment on PRs, check Azure Pipelines run status via GitHub's checks API, without leaving the assistant session — one connection covers both `colorlyb-api` and `colorlyb-web` (see [dev-environment-standards.md](../devops/dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)), since a GitHub App/token grants access per-org, not per-repo config here. Previously listed as "GitHub or Azure DevOps MCP server" while the git platform was still undecided; now settled as GitHub specifically. |
| Playwright MCP server | Drive a real browser for exploratory testing/debugging beyond what the checked-in Playwright test suite (`web` repo's `e2e/`) covers |

Azure, GitHub, Playwright, and Chrome DevTools all wait until there's an actual Azure subscription, repo, and running app to point them at.

## Checkpoints

Standard git commit discipline is the checkpoint mechanism for this project: small, reviewable commits per logical change (one migration, one handler, one doc), following the existing repo convention of never committing without being asked and never force-pushing without explicit confirmation (see the system-level git safety rules this assistant already follows). No project-specific checkpoint tooling beyond that is needed at this stage.
