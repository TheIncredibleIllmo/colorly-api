# Branch Protection and Production Approvals

Goal: **nothing reaches `main` except through a reviewed, green pull request, and nothing reaches Production without an Admin's explicit approval.** This applies to the three repos (`colorly-api`, `colorly-web` and `colorly-e2e`). Today the Admin is you; the settings below say how to add more people later.

## 1. GitHub: protect `main` in both repos

> **Status (2026-12-16): active.** Both repos are public, and each has a `protect-main` ruleset with no bypass: pull request required (0 approvals), conversations resolved, squash merge only, linear history, no force pushes or deletion. `colorly-api` also requires the `colorly-api-ci` check. The branches do not have to be up to date with `main` (turned off 2026-12-19, see below). `colorly-web` has its own pipeline, `colorly-web-ci` (Azure DevOps pipeline 2, registered 2026-12-18, separate from `colorly-api-ci`; it runs on pull requests into `main` only and has no secrets or deploy steps). `colorly-e2e` (the Playwright browser tests, public, created 2026-12-18) has the same `protect-main` ruleset and its own pipeline, `colorly-e2e-ci` (Azure DevOps pipeline 3): it installs, type checks and lists the tests on pull requests into `main`; it does not run them yet because that needs the API and the web app. The ruleset requires the check once the Azure Pipelines GitHub App has access to that repo. CODEOWNERS is not set up. The local guards (`.githooks/pre-push`, `.claude/hooks/protect-main.sh`) stop a mistake before it reaches GitHub.

Use a **ruleset** (Settings → Rules → Rulesets → New branch ruleset) or classic branch protection (Settings → Branches), applied to `main`. Rulesets are the newer mechanism and what I'd use; both can express the same rules *(verify the current UI labels)*.

| Rule | Setting | Why |
|---|---|---|
| Require a pull request before merging | **On**. No direct commits or pushes to `main` | The core restriction: every change goes through a PR |
| Required approving reviews | **0 while you are the only contributor**; set to **1** (and enable CODEOWNERS review) when a second person joins | GitHub does not let an author approve their own PR, so requiring 1 approval with a single contributor would block every merge |
| Require status checks to pass | **On**, with the checks listed below | PR must build and pass unit tests |
| Require branches to be up to date before merging | **Off** (since 2026-12-19) | Azure Pipelines runs one build at a time (one free parallel job). With this on, every merge made each other open PR "behind", and updating a branch queued a new build: a PR could wait behind the whole queue, over and over. A PR that has no conflicts now merges once its own check is green. The cost: a PR is not re-tested against the newest `main` before it merges; the next PR's check, or a run on `main`, catches a clash between two PRs that each pass alone. Conflicts still block the merge |
| Require conversation resolution | **On** | Review comments can't be ignored |
| Require linear history | **On** (squash merge only) | One commit per PR keeps the history, release notes and rollbacks simple |
| Allowed merge methods | **Squash** only | Same |
| Block force pushes | **On** | History can't be rewritten |
| Restrict deletions | **On** | `main` can't be deleted |
| Do not allow bypassing the above | **On, including administrators**: leave the bypass list empty | Otherwise the Admin can push straight to `main`. If you need an emergency exception, temporarily edit the ruleset; that is an auditable, deliberate act |
| Dismiss stale approvals on new commits | **On** (matters once approvals are required) | An approval applies to the code that was reviewed |
| Require signed commits | Optional, later | Extra assurance, not needed for the MVP |

**Required status checks** (select them after each pipeline has run once, since GitHub only lists checks it has seen):

- `colorly-api-ci` on `colorly-api`
- `colorly-web-ci` on `colorly-web`
- `colorly-e2e-ci` on `colorly-e2e`

The exact check name is what the Azure Pipelines GitHub App reports, usually the pipeline name *(verify)*. Do **not** require the `infra-plan` pipeline: it is path-filtered and doesn't run on every PR, so requiring it would block unrelated PRs.

Also add to each repo:

- **`.github/CODEOWNERS`** assigning the Admin as owner of `/azure-pipelines/`, `/infra/`, `/.github/` and `/database/` (api repo) so that, once approvals are required, changes to pipelines, infrastructure and migrations always need the owner's review.
- **A PR template** with a checklist (tests added or updated, docs updated, migration is backward-compatible, version prefix bumped if needed).
- **Dependabot or Renovate** for dependency PRs, which also go through the required checks.

Local guard (optional, belt and braces): a `PreToolUse` hook in each repo's `.claude/settings.json` that blocks `git push` to `main` and `git commit` while on `main` ([../claude-code/claude-code-setup.md](../claude-code/claude-code-setup.md#hooks-claudesettingsjson)). The ruleset is the real enforcement; the hook only stops a mistake before it happens.

## 2. Azure Pipelines: make the PR check run and make it safe

For each repo's `ci` pipeline (Azure DevOps → Pipelines → the pipeline → Edit → Triggers, for GitHub repos):

1. The YAML has `pr: branches: include: [main]` and `trigger: none`, so the pipeline runs on **every PR into `main`** and nothing else ([ci-cd-strategy.md](ci-cd-strategy.md)).
2. Install and authorize the **Azure Pipelines GitHub App** on both repos, so results come back as GitHub checks.
3. **Forks**: under the pipeline's pull-request validation settings, turn **off** "Make secrets available to builds of forks" and require a team member's comment before building a fork PR (matters only if you ever take outside contributions).
4. The CI pipeline must **not** be granted access to the production service connection, the production variable group, or the `prod` environment. Leave "Grant access permission to all pipelines" **off** on those resources and authorize only the CD pipeline. This is what guarantees a PR cannot deploy or read a secret.
5. Set the pipeline's run **timeout** (for example 20 minutes) so a stuck PR build doesn't hold an agent.

## 3. Azure DevOps: protect Production

Everything that can change Production runs in the CD pipelines' `prod` stage, which targets the Azure DevOps **Environment** named `prod`. Configure that environment (Pipelines → Environments → `prod` → Approvals and checks) in **both** projects/pipelines (API and web):

| Check | Setting | Why |
|---|---|---|
| **Approvals** | Approver: **you (the Admin)**; add more approvers later. Enable **"Allow approvers to approve their own runs"** while you are the only approver | Without that option, a run you triggered could never be approved by you |
| Approval **timeout** | For example 3 days; the run is rejected if nobody approves | Stale approvals don't linger |
| **Branch control** | Allow only `refs/heads/main` | A run from a feature branch or a tag can't deploy to Production |
| **Exclusive lock** | On | Only one production deployment at a time |
| *(Optional)* Business hours | Restrict production deploys to hours you are available | Avoids unattended deploys |
| *(Optional)* Required template | Require the CD YAML to extend an approved template | Stops someone editing the pipeline to skip the prod stage; later hardening |

Related permissions:

- **Service connections**: separate connections for Dev and Prod (`azureServiceConnectionDev`, `azureServiceConnectionProd`). Set the Prod connection's **security** so only the CD pipeline (and only after the approval check) can use it.
- **Variable groups**: production secrets (`colorly-secrets-prod`) are readable only by the CD pipeline's `prod` stage. Link them to Key Vault where possible.
- **Who is an Admin**: add yourself to the `prod` environment's approvers and keep the Azure DevOps **Project Administrators** group small. Review it whenever someone joins.
- **Terraform apply (prod)** is inside the `prod` stage, so infrastructure changes to Production are approved by the same gate.
- **Web app**: its Production deploy is the `prod` stage of the web CD pipeline (same approval and branch-control checks), using the Production service connection. There is no separate host dashboard that can deploy `main` on its own, which keeps Azure DevOps the single place where production is approved.

## 4. The resulting flow

```
Developer branch ──PR──► [colorly-*-ci runs: build + unit tests]  ← required, must be green
                          │
                          ▼  (reviewed, squash-merged; direct pushes to main are blocked)
                         main ──► [colorly-*-cd]
                                   build + version stamp ─► integration tests (API) ─► deploy DEV (automatic) ─► E2E
                                   │
                                   ▼  waits for the Admin's approval (branch must be main)
                                   deploy PROD ─► health/version check ─► git tag
```

## 5. Adding a second contributor later

1. Set required approvals to **1** and turn on CODEOWNERS review in both rulesets.
2. Add them to the repos with **Write** (not Admin) access; they cannot bypass the ruleset.
3. Decide whether they can approve Production. Default: no; keep the `prod` approvers list to Admins.
4. Re-check that the bypass list is still empty and that "approvers can approve their own runs" is turned **off** once there are two or more approvers (so deployers can't self-approve).

## Verify in the setup spike

1. The exact GitHub check names the Azure Pipelines app reports, so the right ones are marked required.
2. That a PR from the same repo (not a fork) can run the CI pipeline without any secrets.
3. Branch control and approval checks work for a deployment job that targets the `prod` environment in both pipelines.
4. The ruleset really blocks the Admin: try a direct push to `main` and confirm it is rejected.
