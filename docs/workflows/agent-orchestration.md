# Workflow: Claude and Antigravity working together

Two AI tools build Colorly: **Claude Code** and **Antigravity** (`agy`). Claude is responsible for the result: it plans, hands work to Antigravity, reviews it and opens every pull request. Eduardo is asked only about money, accounts and access.

## Who does what

**Rule of thumb:** if a mistake can cost money, leak a secret, lose data, lock people out or break the pipeline, it is Claude's. If it only shows up as a wrong screen, a failing test or a wrong sentence, Antigravity can do it and a review will catch it.

| Claude | Antigravity | Eduardo only |
|---|---|---|
| Terraform, Azure, pipelines, branch protection | Screens and components in `colorly-web` and `colorly-landing` | Spending money |
| SQL, API routes, sign-in, roles, secrets | Texts in `messages/en.json` and `es.json` | Signing in to an account, two-step sign-in |
| Finding why a deploy or a test really fails | Playwright and Vitest tests for screens | Buying or registering something |
| Reviewing and shipping Antigravity's work | A second opinion on decisions | |

**Grey zone is Claude's:** anything in the web app that touches sign-in, the token or the API client.

```mermaid
flowchart LR
  T[Task] --> O{Risky?}
  O -->|Yes| C[Claude writes it]
  O -->|No| A[Antigravity writes it]
  A --> R[Claude reads the diff, runs lint, types, tests, build]
  C --> PR[Pull request, auto-merge on]
  R --> PR
  PR --> V[AI review and CI] --> M[Merged and deployed]
```

## Decisions

Claude writes the options and its choice, and asks Antigravity for objections. If they agree, or an objection is accepted, work goes on and the reason goes in the doc of that area. Only a decision about money, accounts or access waits for Eduardo.

## Staying out of each other's way

1. **One worktree and branch per task:** `claude/<topic>` or `agy/<topic>`. Run `git worktree list` and `git status` first. Never work on `main`.
2. **One owner per file area.** Two web jobs at once collide in `messages/*.json`, so run them one after the other.
3. **No secrets, tenant ids or client ids** in prompts, files or pull requests. The repos are public.
4. **One pull request per repo per batch**, with tests. All pipelines share one agent, so extra pull requests wait in line.

## How Claude runs Antigravity

1. `git worktree add -b agy/<topic> ../<repo>-wt-<topic> origin/main`, then `npm ci` (a production build does not work through a linked `node_modules`).
2. Write the brief to a file: the task, the files, "do not commit, push or open pull requests", "run lint, types and tests", "if a command is refused, use another way".
3. From the worktree, in the background: `agy --print "$(cat brief.txt)" --settings allow.json --mode accept-edits --add-dir <folder> --output-format stream-json`. The last line of the output is the reply.
4. `allow.json` lists single commands such as `command(npm run)`, `command(npx tsc)`, `command(git diff)`, `command(grep)`. Never `--dangerously-skip-permissions`, and never allow `git commit`, `git push` or `gh`.
5. **Add `--add-dir` for every folder it may read.** One read outside them ends the whole run with no output.
6. Claude reads the reply and the whole diff, runs the checks itself, then commits. The pull request says "Written by Antigravity, reviewed by Claude".

Open work is not listed here: it changes daily and lives in Eduardo's notes.
