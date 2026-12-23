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
| 3 | Load the paint catalog into dev | Claude | To do |
| 4 | Phone test with the real sign-in, now on `dev.colorly.dev` | Eduardo | To do |
| 5 | Hydration error on the phone: reproduce and fix | Antigravity (Claude if sign-in related) | To do |
| 6 | Sign-in look (branding) and Spanish sign-in | Eduardo (design), Claude (Graph calls) | To do |
| 7 | Domain `colorly.dev`: DNS, TLS certificates, `dev`, `api-dev` and `landing-dev` names | Eduardo and Antigravity | Done (api #59 and #60). Check the sign-in address for `dev.colorly.dev` is registered |
| 8 | Alerts and branch protection | Claude | To do |
| 9 | Remove the unused `sort=category` from the API | Claude | To do |
| 10 | UI polish, English and Spanish copy review, accessibility | Antigravity | To do |
| 11 | Tidy: untracked `Colorlyb.*` leftovers, `aspire.config.json`, extractor `AGENTS.md` | Antigravity proposes, Eduardo OKs | To do |
| 12 | Pipeline capacity: seven pipelines now share one free job. Cut the queue first (path filters, CD only on `main`); see the options in the plan | Claude proposes, Eduardo decides | To decide |
| 13 | AI reviewer on pull requests (Claude Code GitHub Action recommended) | Claude sets up, Eduardo decides | To decide |

## Where dev stands today

- Azure `dev` is live: database, Key Vault, queues, API, web app, Functions, a test web app and a landing app. The plan runs on the B2 size.
- The domain `colorly.dev` works with free TLS certificates: `dev.colorly.dev`, `api-dev.colorly.dev` and `landing-dev.colorly.dev`.
- Pipelines: API, web and landing each have a CI and a CD, plus the E2E CI. The latest deploys of API, web and landing succeeded.
- The separate repository `colorly-landing` holds the landing page.
- Setup status and the plan for the dev phase are in [azure-dev-resources.md](../devops/azure-dev-resources.md) and [environments.md](../devops/environments.md).

## When an agent is unsure

Stop, write the question in the pull request or the chat, and wait for Eduardo. Do not guess about money, access, secrets, data or sign-in.
