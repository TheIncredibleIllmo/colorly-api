# CI/CD Strategy: Azure Pipelines

Resolves pendings #9 ("Azure pipelines") and #41 (a CI check that validates build + unit tests on every PR, for both repos). **Azure Pipelines is the single CI/CD engine** for both repos: it validates every pull request and it deploys. An earlier revision added a parallel GitHub Actions workflow for the PR check; that is retired, see [github-actions-ci.md](github-actions-ci.md).

Companion docs: [branch-protection-and-approvals.md](branch-protection-and-approvals.md) (what is required before merge and before production), [versioning.md](versioning.md) (build versions), [environments.md](environments.md) (Development and Production only), [hosting-and-domain.md](hosting-and-domain.md) (everything on Azure, GoDaddy domain).

## Why Azure Pipelines over GitHub Actions

Explicit requirement, and it fits the rest of the stack: Azure Pipelines has first-class integration with Azure DevOps variable groups backed by Key Vault, environments with approvals and checks, and native tasks for App Service deploy, Azure SQL and Terraform that don't need third-party marketplace actions. This is a CI/CD *tool* choice, separate from where the code is hosted: both repos ([dev-environment-standards.md](dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)) live on **GitHub**, and Azure Pipelines connects to each through its GitHub App (a service connection per repo).

## Pipeline definitions: separate PR validation from deployment

Two pipeline definitions per repo. Keeping them separate is what makes the PR check safe and fast: the PR pipeline has **no deploy stage, no secrets and no service connections**, so a pull request, including a malicious or buggy one, cannot deploy anything or read a secret.

| Pipeline (YAML) | Trigger | Does | Required for merge? |
|---|---|---|---|
| **`colorly-api-ci`** (`azure-pipelines/ci.yml`) | **Every PR into `main`** (and pushes to the PR branch) | Restore, **build**, format check, **tests** (including database integration tests), publish test results | **Yes** |
| **`colorly-api-cd`** (`azure-pipelines/cd.yml`) | Push to `main` only (i.e. after a PR merged) | **Browser tests (Playwright) against this commit**, then versioned build and deploy Dev; later **manual-approval** deploy Prod | n/a (post-merge) |
| `colorly-api-infra-plan` (`azure-pipelines/infra-plan.yml`) | PRs that touch `infra/terraform/**` | `terraform plan`, posted to the PR | No (path-filtered, so it doesn't always run) |
| **`colorly-web-ci`** (`azure-pipelines/ci.yml`) | **Every PR into `main`** | `npm ci`, **lint**, **typecheck**, **unit tests** (Vitest), **production build** | **Yes** |
| **`colorly-web-cd`** (`azure-pipelines/cd.yml`) | Push to `main` only | **Browser tests (Playwright) against this commit**, then versioned build and deploy Dev (App Service); later **manual-approval** deploy Prod | n/a (post-merge) |

Each repo's `ci` pipeline mirrors the local commands in `scripts/test.sh` and `scripts/build.sh`, so a failure shows up before a PR is even opened ([dev-environment-standards.md](dev-environment-standards.md#repository-layout)).

### What "validate build and unit tests" means (the required PR check)

- **API**: `scripts/build.sh` (restore, build with warnings as errors, `dotnet format --verify-no-changes`) and `scripts/test.sh` (every test project that exists, currently `Colorly.Api.IntegrationTests`), TRX results published to the PR.
- **Web**: `npm run lint`, `npm run typecheck`, `npm run test` (Vitest), `npm run build` (a production build catches errors lint and unit tests miss).
- The API's database integration tests **are** in the PR check: they need only Docker, which Microsoft-hosted Ubuntu agents have. Playwright E2E is not in the PR check: it runs in the CD pipelines, **before** anything is deployed (below). Every CI stays unit and integration tests only.
- The check must pass, and the branch must have no conflicts with `main`, before GitHub allows the merge. The branch does not have to be up to date with `main`: Azure runs one build at a time, and that rule made every merge re-queue every other PR ([branch-protection-and-approvals.md](branch-protection-and-approvals.md)).

## Browser tests run before the deploy

They are the last safeguard before anything is deployed. Both CD pipelines start the whole app on the build agent (SQL Server, Flyway, Service Bus and storage emulators, Meilisearch, API, Functions, and the web app built as App Service runs it), run Playwright against the commit being released, and publish the deployable packages only if it passes. The steps are one template, `azure-pipelines/templates/local-e2e.yml` in [colorly-e2e](https://github.com/TheIncredibleIllmo/colorly-e2e). No Azure resource and no secret is involved: the sign-in key is made up for each run. The deploy stage runs only from `main`, so a CD pipeline started on a branch tests and stops.

Because the tests run against the commit being built locally on the agent (not against the already-deployed `dev` app), merging a new feature does not fail for lack of a prior deploy. To keep cross-repo changes green across `colorly-api`, `colorly-web`, and `colorly-e2e`, merge additive changes in that order (`api` → `web` → `e2e`). If a coordinated breaking change ever deadlocks between repos, both CD pipelines expose a manual runtime parameter (`runE2E`, default `true`) that can be unchecked on a one-off manual run to unblock the first repo before merging the companion repo with full E2E enabled.

## API CD stages

```
1. Test and package   browser tests with this API and web `main` → publish API + Functions → zip
2. Deploy Dev         Flyway migrate → deploy API and Functions → health and version check   (automatic, `main` only)
3. Deploy Prod        later: approval by an Admin → the SAME artifact → health gate → smoke check → git tag
```

## Web CD stages

```
1. Test and build     browser tests with this web app and API `main` → rebuild with the dev API URL → zip the standalone output
2. Deploy Dev         AzureWebApp@1 → restart → smoke and static-chunk check   (automatic, `main` only)
3. Deploy Prod        later: approval by an Admin → rebuild the same commit with the prod API URL → deploy → smoke check → git tag
```

## What keeps the pipelines fast

The organization has one free parallel job, so every job waits its turn. Therefore: one job does the tests and the packaging (it queues once), `batch: true` on each CD trigger folds the merges that arrive during a run into the next one, docs-only pushes are skipped, and NuGet, npm and the Next.js build cache are kept between runs. Pull request builds cancel superseded runs.

The web app is hosted on Azure App Service ([hosting-and-domain.md](hosting-and-domain.md)) and deployed by Azure Pipelines like the API. There are no per-PR preview deployments: the PR gate is lint, typecheck, unit tests and a production build, and the shared `dev` environment is the preview. `NEXT_PUBLIC_*` values are baked in at build time, so the Production deploy is a rebuild of the same commit with the production API URL, not a promotion of the Dev build; the version string and commit are identical either way.

## Example: `colorly-api` — `azure-pipelines/variables.yml` (shared)

```yaml
variables:
  - name: versionPrefix      # MAJOR.MINOR — bump by PR; see versioning.md
    value: '0.1'
  - name: dotnetVersion
    value: '10.0.x'
```

## Example: `colorly-api` — `azure-pipelines/ci.yml` (PR validation)

The real file is [`azure-pipelines/ci.yml`](../../azure-pipelines/ci.yml). It has no `deployment:` jobs, no `azureSubscription` and no variable groups: nothing in it can touch Azure or a secret.

Since 2026-12-24 every pipeline runs on a **self-hosted agent** on a Mac (pool `Default`; [scripts/build-agent](../../scripts/build-agent/README.md)), after the free Microsoft-hosted minutes ran out. Builds of fork pull requests are off, because the repositories are public. The tuning below was made for the hosted agent (2 vCPU, about 7 GB of memory, little free disk) and still applies to a job running alone:

- The test images are pulled, and unused preinstalled tools removed, in the background while the SDK installs and the build runs.
- Nothing is compiled at host start-up: endpoints call their handlers directly and the Request Delegate Generator builds the parameter binding at compile time, so each of the many test hosts starts cheaply. (Until 2026-12-18 Wolverine compiled handler code in every test host, which used most of the agent's memory; see [backend-architecture.md](../architecture/backend-architecture.md#decision-no-mediator-endpoints-call-their-handlers-2026-12-18).)
- Unit and integration tests are separate steps that reuse the Release build, each with a timeout, so a stuck run fails in minutes and the log shows which half it was in.

## Example: `colorly-api` — `azure-pipelines/cd.yml` (merge to main)

```yaml
trigger:
  branches:
    include: [main]
pr: none

pool:
  vmImage: 'ubuntu-latest'

variables:
  - template: variables.yml
  - group: colorly-secrets          # Key Vault-backed; this pipeline only, never the CI pipeline
  - name: buildCounter
    value: $[counter(variables['versionPrefix'], 1)]

name: $(versionPrefix).$(buildCounter)      # e.g. 0.1.42 — this is the API's release version

stages:
  - stage: Build
    jobs:
      - job: Build
        steps:
          - task: UseDotNet@2
            inputs:
              version: $(dotnetVersion)
          - script: dotnet build --configuration Release -warnaserror -p:Version=$(Build.BuildNumber)
            displayName: 'Build (version stamped from the build number; git commit is appended automatically)'
          - script: dotnet publish src/Colorly.Api --configuration Release --no-build -p:Version=$(Build.BuildNumber) -o $(Build.ArtifactStagingDirectory)/api
          - task: ArchiveFiles@2
            inputs:
              rootFolderOrFile: '$(Build.ArtifactStagingDirectory)/api'
              includeRootFolder: false
              archiveFile: '$(Build.ArtifactStagingDirectory)/colorly-api-$(Build.BuildNumber).zip'
          - publish: '$(Build.ArtifactStagingDirectory)/colorly-api-$(Build.BuildNumber).zip'
            artifact: api

  - stage: IntegrationTest
    dependsOn: Build
    jobs:
      - job: Integration
        steps:
          - script: docker info
            displayName: 'Docker is required by Testcontainers'
          - script: dotnet test --project tests/Colorly.Api.IntegrationTests --configuration Release
            displayName: 'Integration tests (Testcontainers SQL Server + Redis)'

  - stage: DeployDev
    dependsOn: [Build, IntegrationTest]
    jobs:
      - deployment: Deploy
        environment: 'dev'
        strategy:
          runOnce:
            deploy:
              steps:
                - task: TerraformTaskV4@4
                  inputs: { command: 'apply', workingDirectory: 'infra/terraform/environments/dev' }
                - task: AzureWebApp@1
                  inputs:
                    azureSubscription: '$(azureServiceConnectionDev)'
                    appName: 'colorly-api-dev'
                    package: '$(Pipeline.Workspace)/api/colorly-api-$(Build.BuildNumber).zip'
                - script: docker run --rm -v $(System.DefaultWorkingDirectory)/database:/flyway/sql flyway/flyway -url=$(SQL_CONNECTION_STRING_DEV) migrate
                  displayName: 'Flyway migrate (dev)'
                - script: ./scripts/health-gate.sh https://api-dev.<domain>/health/ready
                  displayName: 'Health gate (dev) — retries /health/ready, see docs/observability/health-checks.md'
                - script: ./scripts/version-check.sh https://api-dev.<domain>/version $(Build.BuildNumber)
                  displayName: 'Confirm the deployed version equals this build'
                - script: ./scripts/read-speed-check.sh https://api-dev.<domain> 3
                  displayName: 'Catalog reads answer within 3 seconds'   # the lists, a paint, its harmonies

  - stage: DeployProd
    dependsOn: DeployDev
    condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/main'))
    jobs:
      - deployment: Deploy
        environment: 'prod'        # Approvals and checks on this environment: Admin approval + branch control — see branch-protection-and-approvals.md
        strategy:
          runOnce:
            deploy:
              steps:
                - checkout: self
                  persistCredentials: true     # needed to push the release tag below
                - task: TerraformTaskV4@4
                  inputs: { command: 'apply', workingDirectory: 'infra/terraform/environments/prod' }
                - task: AzureWebApp@1
                  inputs:
                    azureSubscription: '$(azureServiceConnectionProd)'
                    appName: 'colorly-api-prod'
                    package: '$(Pipeline.Workspace)/api/colorly-api-$(Build.BuildNumber).zip'   # the artifact built once and tested on dev
                - script: docker run --rm -v $(System.DefaultWorkingDirectory)/database:/flyway/sql flyway/flyway -url=$(SQL_CONNECTION_STRING_PROD) migrate
                  displayName: 'Flyway migrate (prod)'
                - script: ./scripts/health-gate.sh https://api.<domain>/health/ready
                  displayName: 'Health gate (prod)'
                - script: ./scripts/version-check.sh https://api.<domain>/version $(Build.BuildNumber)
                  displayName: 'Confirm the deployed version equals this build'
                - script: |
                    git tag api-v$(Build.BuildNumber) $(Build.SourceVersion)
                    git push origin api-v$(Build.BuildNumber)
                  displayName: 'Tag the release commit'
```

The same zip is deployed to Dev and then Production, so what runs in production is exactly what ran in Dev. Separate service connections and secret variables per environment keep dev credentials unable to touch production ([branch-protection-and-approvals.md](branch-protection-and-approvals.md)).

## Example: `colorly-web` — `azure-pipelines/ci.yml` (PR validation)

```yaml
trigger: none
pr:
  branches:
    include: [main]
  autoCancel: true

pool:
  vmImage: 'ubuntu-latest'

variables:
  - template: variables.yml          # versionPrefix: '0.1'
  - name: buildCounter
    value: $[counter(variables['versionPrefix'], 1)]

name: $(versionPrefix).$(buildCounter)-pr

steps:
  - task: NodeTool@0
    inputs: { versionSpec: '22.x' }
  - script: npm ci
  - script: npm run lint
  - script: npm run typecheck
  - script: npm run test
    displayName: 'Vitest — see colorly-web/docs/unit-testing-strategy.md'
  - script: npm run build
    displayName: 'Production build'
    env:
      NEXT_PUBLIC_API_URL: 'https://api-dev.<domain>'     # public URL, not a secret
      NEXT_PUBLIC_APP_VERSION: $(Build.BuildNumber)
```

## `colorly-web` — `azure-pipelines/cd.yml`

See the file itself in [colorly-web](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/azure-pipelines/cd.yml); the stages are listed under [Web CD stages](#web-cd-stages).

## Environment approval gates

- **`dev`** deploys automatically after merge to `main` (and after the integration tests pass, for the API).
- **`prod`** needs an explicit approval from an **Admin** (you, for now) on the Azure DevOps `prod` environment, for **both** the API and the web pipeline, plus a branch-control check so only `main` can reach it. Check the dev E2E run before approving; deploy the API first when a release changes the API contract. The full list of approvals, checks and permissions to configure is in [branch-protection-and-approvals.md](branch-protection-and-approvals.md#3-azure-devops-protect-production).
- The post-deploy **version check** and a smoke check run in every deploy; a failed check fails the pipeline and stops the next stage.

## Secrets

- **API pipeline (CD)**: connection strings, Terraform service principal credentials and Flyway URLs come from the `colorly-secrets` variable group, linked to Azure Key Vault. Production-only secrets are in a separate group (`colorly-secrets-prod`) that only the `prod` stage can use.
- **Web pipeline (CD)**: needs no secrets to build or deploy (`NEXT_PUBLIC_API_URL` is a public URL). The web app's server-only variables (`ENTRA_CLIENT_SECRET`, `NEXTAUTH_SECRET`) are App Service app settings that Terraform sets as **Key Vault references**, resolved at runtime by the app's Managed Identity, so they never pass through the pipeline. Deploys use the same per-environment service connections as the API.
- **CI pipelines (PR validation)** use **no** secrets and no service connections.

This is the pipeline's use of Key Vault (writing secret values in at deploy time). For how the *running* API reads secrets, and how a laptop gets them, see [../infrastructure/secrets-management.md](../infrastructure/secrets-management.md).
