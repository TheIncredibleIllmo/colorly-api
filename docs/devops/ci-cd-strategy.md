# CI/CD Strategy: Azure Pipelines

Resolves pendings #9 ("Azure pipelines") and #41 (a CI check that validates build + unit tests on every PR, for both repos). **Azure Pipelines is the single CI/CD engine** for both repos: it validates every pull request and it deploys. An earlier revision added a parallel GitHub Actions workflow for the PR check; that is retired, see [github-actions-ci.md](github-actions-ci.md).

Companion docs: [branch-protection-and-approvals.md](branch-protection-and-approvals.md) (what is required before merge and before production), [versioning.md](versioning.md) (build versions), [environments.md](environments.md) (Development and Production only), [hosting-and-domain.md](hosting-and-domain.md) (everything on Azure, GoDaddy domain).

## Why Azure Pipelines over GitHub Actions

Explicit requirement, and it fits the rest of the stack: Azure Pipelines has first-class integration with Azure DevOps variable groups backed by Key Vault, environments with approvals and checks, and native tasks for App Service deploy, Azure SQL and Terraform that don't need third-party marketplace actions. This is a CI/CD *tool* choice, separate from where the code is hosted: both repos ([dev-environment-standards.md](dev-environment-standards.md#repository-split-two-github-repos-not-a-monorepo)) live on **GitHub**, and Azure Pipelines connects to each through its GitHub App (a service connection per repo).

## Pipeline definitions: separate PR validation from deployment

Two pipeline definitions per repo. Keeping them separate is what makes the PR check safe and fast: the PR pipeline has **no deploy stage, no secrets and no service connections**, so a pull request, including a malicious or buggy one, cannot deploy anything or read a secret.

| Pipeline (YAML) | Trigger | Does | Required for merge? |
|---|---|---|---|
| **`colorly-api-ci`** (`azure-pipelines/ci.yml`) | **Every PR into `main`** (and pushes to the PR branch) | Restore, **build**, format check, **unit + architecture tests**, publish test results | **Yes** |
| **`colorly-api-cd`** (`azure-pipelines/cd.yml`) | Push to `main` only (i.e. after a PR merged) | Versioned build, integration tests, deploy Dev, **manual-approval** deploy Prod | n/a (post-merge) |
| `colorly-api-infra-plan` (`azure-pipelines/infra-plan.yml`) | PRs that touch `infra/terraform/**` | `terraform plan`, posted to the PR | No (path-filtered, so it doesn't always run) |
| **`colorly-web-ci`** (`azure-pipelines/ci.yml`) | **Every PR into `main`** | `npm ci`, **lint**, **typecheck**, **unit tests** (Vitest), **production build** | **Yes** |
| **`colorly-web-cd`** (`azure-pipelines/cd.yml`) | Push to `main` only | Versioned build, deploy Dev (App Service), Playwright E2E, **manual-approval** deploy Prod (App Service) | n/a (post-merge) |

Each repo's `ci` pipeline mirrors the local commands in `scripts/test.sh` and `scripts/build.sh`, so a failure shows up before a PR is even opened ([dev-environment-standards.md](dev-environment-standards.md#repository-layout)).

### What "validate build and unit tests" means (the required PR check)

- **API**: `dotnet build -c Release -warnaserror` (warnings as errors, including nullable warnings), `dotnet format --verify-no-changes`, `dotnet test` for `Colorly.Api.Tests` (unit + architecture), TRX results published to the PR.
- **Web**: `npm run lint`, `npm run typecheck`, `npm run test` (Vitest), `npm run build` (a production build catches errors lint and unit tests miss).
- Integration tests (Testcontainers) and Playwright E2E are **not** in the PR check: they are slower and need Docker or deployed environments. Integration tests run in the CD pipeline before anything deploys; E2E runs against `dev` after the dev deploy. If they prove cheap enough, the integration tests can be added to the PR pipeline later without changing the rest.
- The check must pass and the branch must be up to date with `main` before GitHub allows the merge ([branch-protection-and-approvals.md](branch-protection-and-approvals.md)).

## API CD stages

```
1. Version + Build + Package         (stamps the build number, publishes a versioned zip artifact, runs Wolverine `codegen write`)
2. Integration Test                  (Testcontainers SQL Server + Redis)
3. Deploy Dev                        (Terraform apply dev → deploy API → Flyway migrate → health gate)   — automatic
   → success also triggers the web CD pipeline's E2E stage against dev
4. Deploy Prod                       (approval by an Admin → Terraform apply prod → deploy the SAME artifact → Flyway migrate → health gate → smoke check → git tag)
```

## Web CD stages

```
1. Version + Build + Test            (lint, typecheck, Vitest, build)
2. Deploy Dev                        (build with the dev API URL → zip the standalone output → AzureWebApp@1 to colorly-web-dev → smoke + version check on https://dev.<domain>)   — automatic
3. Playwright E2E (dev)              (also triggered remotely when the api CD pipeline's Deploy Dev succeeds)
4. Deploy Prod                       (approval by an Admin → rebuild the same commit with the prod API URL → AzureWebApp@1 to colorly-web-prod → smoke + version check on https://www.<domain> → git tag)
```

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

```yaml
trigger: none          # CI runs for PRs; CD handles pushes to main
pr:
  branches:
    include: [main]
  autoCancel: true     # a new push to the PR cancels the previous run

pool:
  vmImage: 'ubuntu-latest'

variables:
  - template: variables.yml
  - name: buildCounter
    value: $[counter(variables['versionPrefix'], 1)]

name: $(versionPrefix).$(buildCounter)-pr

steps:
  - task: UseDotNet@2
    inputs:
      version: $(dotnetVersion)
  - script: dotnet restore
  - script: dotnet build --configuration Release --no-restore -warnaserror -p:Version=$(versionPrefix).$(buildCounter)
    displayName: 'Build (warnings are errors)'
  - script: dotnet format --verify-no-changes --no-restore
    displayName: 'Format check'
  - script: dotnet test --project tests/Colorly.Api.Tests --configuration Release --no-build --results-directory $(Agent.TempDirectory)/trx -- --report-xunit-trx
    displayName: 'Unit + architecture tests'
  - task: PublishTestResults@2
    condition: succeededOrFailed()
    inputs:
      testResultsFormat: 'VSTest'
      testResultsFiles: '$(Agent.TempDirectory)/trx/*.trx'
```

No `deployment:` jobs, no `azureSubscription`, no variable groups: nothing here can touch Azure or a secret.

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
          - script: dotnet run --project src/Colorly.Api --configuration Release --no-build -- codegen write
            displayName: 'Pre-generate Wolverine handler code (TypeLoadMode.Static in production)'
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
    displayName: 'Vitest — see docs/frontend/unit-testing-strategy.md'
  - script: npm run build
    displayName: 'Production build'
    env:
      NEXT_PUBLIC_API_URL: 'https://api-dev.<domain>'     # public URL, not a secret
      NEXT_PUBLIC_APP_VERSION: $(Build.BuildNumber)
```

## Example: `colorly-web` — `azure-pipelines/cd.yml` (merge to main)

```yaml
trigger:
  branches:
    include: [main]
pr: none

resources:
  pipelines:
    - pipeline: apiCd
      source: colorly-api-cd
      trigger:
        stages: [DeployDev]     # re-run E2E when the API's dev deploy (health gate included) succeeds

pool:
  vmImage: 'ubuntu-latest'

variables:
  - template: variables.yml
  - name: buildCounter
    value: $[counter(variables['versionPrefix'], 1)]

name: $(versionPrefix).$(buildCounter)      # e.g. 0.1.17 — the web app's release version

stages:
  - stage: BuildAndTest
    jobs:
      - job: Verify
        steps:
          - task: NodeTool@0
            inputs: { versionSpec: '22.x' }
          - script: npm ci && npm run lint && npm run typecheck && npm run test

  - stage: DeployDev
    dependsOn: BuildAndTest
    jobs:
      - deployment: DeployWeb
        environment: 'dev'
        strategy:
          runOnce:
            deploy:
              steps:
                - checkout: self
                - task: NodeTool@0
                  inputs: { versionSpec: '22.x' }
                - script: npm ci && npm run build
                  displayName: 'Build for dev (NEXT_PUBLIC_* are inlined here, so dev and prod are separate builds of the same commit)'
                  env:
                    NEXT_PUBLIC_API_URL: 'https://api-dev.<domain>'
                    NEXT_PUBLIC_APP_VERSION: $(Build.BuildNumber)
                    NEXT_PUBLIC_GIT_SHA: $(Build.SourceVersion)
                - script: |
                    cp -r public .next/standalone/public
                    mkdir -p .next/standalone/.next && cp -r .next/static .next/standalone/.next/static
                  displayName: 'Assemble standalone output (output: standalone)'
                - task: ArchiveFiles@2
                  inputs:
                    rootFolderOrFile: '.next/standalone'
                    includeRootFolder: false
                    archiveFile: '$(Build.ArtifactStagingDirectory)/colorly-web-dev-$(Build.BuildNumber).zip'
                - task: AzureWebApp@1
                  inputs:
                    azureSubscription: '$(azureServiceConnectionDev)'
                    appName: 'colorly-web-dev'
                    package: '$(Build.ArtifactStagingDirectory)/colorly-web-dev-$(Build.BuildNumber).zip'
                    startUpCommand: 'node server.js'
                - script: ./scripts/health-gate.sh https://dev.<domain>/
                  displayName: 'Smoke check (dev)'
                - script: ./scripts/version-check.sh https://dev.<domain>/version.json $(Build.BuildNumber)
                  displayName: 'Confirm the deployed version equals this build (the web app serves /version.json)'

  - stage: E2E
    dependsOn: DeployDev
    jobs:
      - job: ContractCheck
        steps:
          - script: |
              npx openapi-typescript https://api-dev.<domain>/openapi/v1.json -o /tmp/api-types.ts
              diff /tmp/api-types.ts src/lib/api-types.ts
            displayName: 'API contract drift check — see docs/api/openapi-tooling.md'
      - job: Playwright
        dependsOn: ContractCheck
        steps:
          - script: npx playwright test --config=e2e/playwright.config.ts
            env: { BASE_URL: 'https://dev.<domain>' }

  - stage: DeployProd
    dependsOn: E2E
    condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/main'))
    jobs:
      - deployment: DeployWeb
        environment: 'prod'      # Admin approval + branch control — see branch-protection-and-approvals.md
        strategy:
          runOnce:
            deploy:
              steps:
                - checkout: self
                  persistCredentials: true     # needed to push the release tag below
                - task: NodeTool@0
                  inputs: { versionSpec: '22.x' }
                - script: npm ci && npm run build
                  displayName: 'Rebuild the same commit with the production API URL'
                  env:
                    NEXT_PUBLIC_API_URL: 'https://api.<domain>'
                    NEXT_PUBLIC_APP_VERSION: $(Build.BuildNumber)
                    NEXT_PUBLIC_GIT_SHA: $(Build.SourceVersion)
                # …assemble standalone + zip exactly as in DeployDev, then:
                - task: AzureWebApp@1
                  inputs:
                    azureSubscription: '$(azureServiceConnectionProd)'
                    appName: 'colorly-web-prod'
                    package: '$(Build.ArtifactStagingDirectory)/colorly-web-prod-$(Build.BuildNumber).zip'
                    startUpCommand: 'node server.js'
                - script: ./scripts/health-gate.sh https://www.<domain>/
                  displayName: 'Smoke check (prod)'
                - script: ./scripts/version-check.sh https://www.<domain>/version.json $(Build.BuildNumber)
                  displayName: 'Confirm the deployed version equals this build'
                - script: |
                    git tag web-v$(Build.BuildNumber) $(Build.SourceVersion)
                    git push origin web-v$(Build.BuildNumber)
                  displayName: 'Tag the release commit'
```

No Terraform and no Flyway step in this pipeline: the Azure resources for both apps (App Service plan, the two web apps, custom hostnames and managed certificates, app settings including Key Vault references) are provisioned by the api repo's Terraform, since `infra/` lives there ([../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)). This pipeline builds, tests and deploys the web app code only.

## Environment approval gates

- **`dev`** deploys automatically after merge to `main` (and after the integration tests pass, for the API).
- **`prod`** needs an explicit approval from an **Admin** (you, for now) on the Azure DevOps `prod` environment, for **both** the API and the web pipeline, plus a branch-control check so only `main` can reach it. Check the dev E2E run before approving; deploy the API first when a release changes the API contract. The full list of approvals, checks and permissions to configure is in [branch-protection-and-approvals.md](branch-protection-and-approvals.md#3-azure-devops-protect-production).
- The post-deploy **version check** and a smoke check run in every deploy; a failed check fails the pipeline and stops the next stage.

## Secrets

- **API pipeline (CD)**: connection strings, Terraform service principal credentials and Flyway URLs come from the `colorly-secrets` variable group, linked to Azure Key Vault. Production-only secrets are in a separate group (`colorly-secrets-prod`) that only the `prod` stage can use.
- **Web pipeline (CD)**: needs no secrets to build or deploy (`NEXT_PUBLIC_API_URL` is a public URL). The web app's server-only variables (`ENTRA_CLIENT_SECRET`, `NEXTAUTH_SECRET`) are App Service app settings that Terraform sets as **Key Vault references**, resolved at runtime by the app's Managed Identity, so they never pass through the pipeline. Deploys use the same per-environment service connections as the API.
- **CI pipelines (PR validation)** use **no** secrets and no service connections.

This is the pipeline's use of Key Vault (writing secret values in at deploy time). For how the *running* API reads secrets, and how a laptop gets them, see [../infrastructure/secrets-management.md](../infrastructure/secrets-management.md).
