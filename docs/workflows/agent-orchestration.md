# Workflow: Claude and Antigravity working together

Two AI tools help build Colorly: **Claude Code** and **Antigravity**. This page says who does what, how they stay out of each other's way, and what is next. Eduardo reviews it and decides; if an agent is unsure, it stops and asks him.

## The rule of thumb

- **Claude** takes work where a mistake can cost money, leak a secret, lose data, lock people out or break the pipeline.
- **Antigravity** takes work where a mistake only shows up as a wrong screen, a failing test or a wrong sentence, and a pull request review would catch it.
- **Eduardo** decides anything that spends money or gives access, and merges every pull request.

## Who does what

| Claude (hard, high risk) | Antigravity (UI, low risk) | Eduardo only |
|---|---|---|
| Terraform, Azure resources, server size, budget | Web screens and components in `colorly-web` | Any OK that spends money or gives access |
| Azure DevOps pipelines, branch protection | Texts in `messages/en.json` and `es.json` | Buying `colorly.dev`, GoDaddy nameservers |
| SQL migrations, stored procedures, Flyway | Playwright test code in `colorly-e2e` | The phone test with the real sign-in |
| API routes, sign-in, roles, Graph, Key Vault, secrets | Doc fixes and wording | Logo, background and colors for sign-in |
| Finding why a deploy or a test fails for real | Vitest tests for screens | Merging pull requests |
| Loading the paint catalog | Accessibility and phone-layout polish | Choosing the next task |

**Grey zone: ask Claude first.** Anything in `colorly-web` that touches sign-in, the token or the API client. When a test fails because of an app bug, Claude finds the cause; then Antigravity can fix the test or the screen.

## How they stay out of each other's way

1. **Own worktree and branch per task.** A worktree is a second copy of the repo folder on its own branch. Claude uses `claude/<topic>`, Antigravity uses `agy/<topic>`.
2. **One owner per file area.** A task names the files it may touch. If it needs more, it stops and hands off.
3. **Never on `main`.** Every change is a pull request. The hooks in `.claude/hooks` already guard this, and `.agents/hooks.json` reuses them for Antigravity.
4. **One task board** (below). Read it first, update your row when you start and finish.
5. **No secrets, tenant ids or client ids** in prompts, files or pull requests. This repo is public.
6. **Handoff note** in each pull request description: what changed, what to check, what comes next.
7. Before editing, run `git status` and `git worktree list` to see what the other agent holds.

```mermaid
flowchart LR
  T[Task on the board] --> O{Who owns it?}
  O -->|Hard or risky| C[Claude: claude/ branch]
  O -->|UI or low risk| A[Antigravity: agy/ branch]
  O -->|Money or access| E[Eduardo decides]
  C --> PR[Pull request]
  A --> PR
  E --> C
  PR --> R[Eduardo reviews and merges]
```

## Task board (2026-12-23)

| # | Task | Owner | Status |
|---|---|---|---|
| 0 | Dev server B1 to B2 and budget US$20 to US$40 | Eduardo decided, Antigravity wrote it | Done (api #59, merged) |
| 1 | Dev browser tests failing on account delete and sign-out | Claude | Mostly fixed: after the B2 upgrade and the web deploy fixes (web #55 to #57) the last `colorly-web-cd` run passed. One run before it still failed, so watch for flaky runs |
| 2 | Fix a test or a screen if a failure comes back and the cause is the test or the UI | Antigravity | Only if 1 comes back |
| 2b | Fix the API or sign-in side, if the cause is there | Claude | Only if 1 comes back |
| 3 | Load the paint catalog into dev | Eduardo (Admin > Import in the app) | Must be a real Admin, not a test sign-in: the test-data purge also removes imports and paints made by test users. The CSV files are in `colorly-extractor/output` |
| 4 | Phone test with the real sign-in, now on `dev.colorly.dev` | Eduardo | To do |
| 5 | Hydration error on the phone: reproduce and fix | Antigravity (Claude if sign-in related) | To do |
| 6 | Sign-in look (branding) and Spanish sign-in | Eduardo (design), Claude (Graph calls) | To do |
| 7 | Domain `colorly.dev`: DNS, TLS certificates, `dev`, `api-dev` and `landing-dev` names | Eduardo and Antigravity | Done (api #59 and #60). Check the sign-in address for `dev.colorly.dev` is registered |
| 8 | Alerts and branch protection | Claude | Done 2026-12-23: the four alerts are applied (api, web and e2e already had the `protect-main` rule; `colorly-landing` now has it too, without a required check because its CI does not report to GitHub) |
| 9 | Remove the unused `sort=category` from the API | Claude | Done: removed from the sort list, the three list procedures and its test (it was last, so no other sort code moved) |
| 10 | UI polish, English and Spanish copy review, accessibility | Antigravity | To do |
| 11 | Tidy: untracked `Colorlyb.*` leftovers, `aspire.config.json`, extractor `AGENTS.md` | Antigravity proposes, Eduardo OKs | To do |
| 12 | Pipeline capacity: seven pipelines share one free job. Autocancel and CD-only-on-`main` already existed. Added: CD skips docs-only pushes. CI is not path-filtered, because a required check that never runs blocks merging | Claude | Done in api #62 and a web pull request; watch the queue and decide on a paid job later |
| 13 | AI reviewer on pull requests (Claude Code GitHub Action) | Eduardo | Workflows merged on every repo on 2026-12-23 (`.github/workflows/claude-code-review.yml` reviews each pull request, `claude.yml` answers `@claude`); the key is a GitHub secret in all five repos. Checked on 2026-12-23: it posts "No issues found" on clean pull requests (api #76, e2e #20), and on a throwaway pull request with two planted bugs it left an inline comment on each, with a fix. Done |
| 14 | Entra sign-in page shows an error panel (code 50058) though sign-in works | Claude | Closed, no app change. The Entra sign-in log for that correlation id shows one sign-in that **succeeded** (code 0 at 02:45:21) after a "Keep me signed in" prompt (code 50140, 02:45:12). 50058 is not in the log: it is the sign-in page's own silent session check, shown in its troubleshooting panel before the person signs in. Our sign-in request is clean (no `prompt=none`). If it keeps annoying people, the lever is Entra's sign-in settings, not our code |
| 15 | Desktop "delete the account" browser test fails: the page stays on `/en/account` for 15 s | Claude finds the cause, Antigravity fixes the test | Done: the API answers `DELETE /users/me` in 50 to 70 ms, so the wait was in the web sign-out and redirect on a cold server. e2e #19 warms the app up and waits for the responses; the next dev run passed (101 of 101). e2e #20 gives the sign-out test in `auth.spec.ts` the same `test.slow()`, because its 45 s retry was longer than the 30 s test limit |
| 16a | Admin lists need a total count to show "Page 1 of N" | Claude | Done: api #65 `GET /admin/users/count?q=` and api #75 `GET /admin/paints/imports/count`, both return `{ total }`. Paints already return `Total`. Brands are not paged. The web Imports tab can now show "Page X of N" |
| 16b | One pagination component (Previous, "Page 1 of N", Next) on every Admin list, replacing "Load more" on Paints | Antigravity | After 16a. Files: `src/features/admin/components/*Tab.tsx`, a shared component, `messages/en.json` and `es.json`, Vitest tests |
| 17 | More Playwright tests (Admin pagination, sign-out, account, language) | Antigravity | After 15 and 16b, each test written with its feature, in `colorly-e2e` |
| 18 | API telemetry to Application Insights, basic alerts (5xx, slow, CPU, memory), CD skips docs-only pushes | Claude | Done: telemetry works since api #62 (role name fixed in api #68). The alerts (5xx, slow, CPU, memory) were applied alone with `-target=module.alerts` after Eduardo approved. The Functions drift (Application Insights setting, `SCM_DO_BUILD_DURING_DEPLOYMENT`) is fixed in api #76: a plan against dev says no changes |
| 20 | Graph answers 403 when the dev API reads Admin roles (`appRoleAssignedTo`) | Claude | Seen in Application Insights. The Admin user list then shows no roles. Needs the Graph permissions checked with `scripts/setup-graph.sh`, which needs Eduardo's `colorly-dev` sign-in |

## Dev test data

The browser tests leave test users, brands, paints, imports and recipes in dev. The purge (`POST /admin/e2e/purge`) only runs after a passing run. On 2026-12-23 it was run by hand: 72 users, 6 brands, 58 paints, 2 imports and 12 recipes were removed. It only matches test markers (ids starting `e2e-`, `painter-` or `other-`, brands named `E2E Brand`).

## How Claude runs Antigravity

Claude can start Antigravity itself with its command-line print mode, so nobody has to paste prompts. Each job gets its own worktree and branch, runs in the background, and ends with a reply that Claude reads before anything is committed.

1. `git worktree add -b agy/<topic> ../<repo>-wt-<topic> origin/main`, then link `node_modules` for quick tests. For a real production build run `npm ci` in the worktree, because Next.js will not build through a link.
2. Write the prompt to a file (task, files, rules, "do not commit, push or open pull requests", "run lint, types and tests").
3. Run `agy --print "$(cat prompt.txt)" --settings allow.json --mode accept-edits --add-dir <worktree> --output-format stream-json` from the worktree, in the background. `allow.json` is session-only and lists program-level rules such as `command(npm run)`, `command(npx tsc)`, `command(git status)`, `command(git diff)`, `command(grep)`, `command(ls)`. Never `--dangerously-skip-permissions`; never allow `git commit`, `git push` or `gh`.
4. Headless mode ends the whole run at the first command that is not allowed, and it cannot answer a prompt. So: tell it to use single plain commands (no `;`, `&&`, pipes), allow read-only tools such as `which` and `git show`, and add `--add-dir` for every folder it must read (the linked `node_modules`, the API repo).
5. When it ends, Claude reads the reply, runs lint, types, tests and the build itself, reads the diff, then commits, pushes and opens the pull request with auto-merge. Pull requests say "Written by Antigravity, reviewed by Claude".

## Prompts to give Antigravity

These are the briefs Claude gives Antigravity (see above). Eduardo can also paste one into Antigravity by hand. Each one works in its own worktree on an `agy/` branch.

1. **Pagination (task 16b).** "In colorly-web, make every Admin list use one shared pagination component like the Users tab: Previous, 'Page X of N', Next. Users gets its total from `GET /api/v1/admin/users/count?q=` (returns `{ total }`); Paints already return `Total`. Replace 'Load more' on the Paints tab. Tell me if Brands or Imports lists need a count too; do not change the API. Add the text to `messages/en.json` and `es.json`, add Vitest tests, work in a new worktree on branch `agy/admin-pagination`, and open one pull request with auto-merge on."
2. **Delete-account test (task 15).** "In colorly-e2e, the desktop test 'deleting the account needs the word DELETE, then signs the person out' fails on dev: the page stays on /en/account for 15 s. The API call takes 50 to 70 ms, so the wait is in the web app's sign-out and redirect on a cold server. Warm up the web app before the test, wait for the sign-out response, and check the URL with a 30 s limit. If it is still slow, report what /en/explore does on a cold server. Branch `agy/delete-account-test`, one pull request, auto-merge on."
3. **More tests (task 17).** "After the two pull requests above are merged, add Playwright tests in colorly-e2e for the Admin pagination (Users and Paints), sign-out, and the language switch, each with a clear name. Branch `agy/more-tests`, one pull request, auto-merge on."

## Where dev stands today

- Azure `dev` is live: database, Key Vault, queues, API, web app, Functions, a test web app and a landing app. The plan runs on the B2 size.
- The domain `colorly.dev` works with free TLS certificates: `dev.colorly.dev`, `api-dev.colorly.dev` and `landing-dev.colorly.dev`.
- Pipelines: API, web and landing each have a CI and a CD, plus the E2E CI. The latest deploys of API, web and landing succeeded.
- The separate repository `colorly-landing` holds the landing page.
- Setup status and the plan for the dev phase are in [azure-dev-resources.md](../devops/azure-dev-resources.md) and [environments.md](../devops/environments.md).

## When an agent is unsure

Stop, write the question in the pull request or the chat, and wait for Eduardo. Do not guess about money, access, secrets, data or sign-in.
