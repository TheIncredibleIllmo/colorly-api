# GitHub Actions: Build + Test Status Checks (superseded)

**Status: superseded and not adopted.** An earlier revision added a GitHub Actions workflow (`.github/workflows/ci.yml`) to each repo so GitHub's branch protection could require a native build + unit-test check. The decision changed: **Azure Pipelines is the single CI/CD engine**, and its PR-validation pipeline (`colorlyb-api-ci`, `colorlyb-web-ci`) runs on every pull request and is the required status check.

Why the change:

- One system to maintain instead of two copies of the same commands that could drift.
- Azure Pipelines already reports back to GitHub as a check through its GitHub App, so branch protection can require it directly.
- The Admin asked for the Azure CI pipeline to validate every PR.

Where the details now live:

| Topic | Doc |
|---|---|
| What the PR pipeline runs (build, format, unit + architecture tests; lint, typecheck, unit tests, build) | [ci-cd-strategy.md](ci-cd-strategy.md#pipeline-definitions-separate-pr-validation-from-deployment) |
| Branch protection, required checks, no direct pushes to `main`, Admin approval for Production | [branch-protection-and-approvals.md](branch-protection-and-approvals.md) |
| Build versions | [versioning.md](versioning.md) |

If GitHub-hosted runners are ever wanted back (for example to avoid Azure DevOps parallel-job limits), the workflow would be a thin wrapper around `scripts/build.sh` and `scripts/test.sh` and would be added as a *second* required check.
