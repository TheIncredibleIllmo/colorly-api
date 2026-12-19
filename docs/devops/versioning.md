# Build Versioning: API and Web

Both applications carry a build version that is **stamped by the CD pipeline, visible at runtime, attached to telemetry, and recorded as a git tag** when it reaches production. Nobody edits a version number by hand except the `MAJOR.MINOR` prefix.

## Scheme

```
<MAJOR>.<MINOR>.<BUILD>            e.g. 0.1.42           ← release version (Azure Pipelines build number)
<MAJOR>.<MINOR>.<BUILD>+<sha>      e.g. 0.1.42+a1b2c3d   ← full / informational version (adds the git commit)
```

- **`MAJOR.MINOR`** lives in one place per repo, `azure-pipelines/variables.yml` (`versionPrefix`). Bump it **by pull request** when you want to signal something: `MINOR` for a notable release, `MAJOR` for a breaking change (for the API, a new URL version such as `/api/v2`; see [../api/api-contract.md](../api/api-contract.md)). Start at `0.1` while the MVP is pre-release; `1.0` is the first public release.
- **`BUILD`** is an Azure Pipelines counter scoped to the prefix (`$[counter(variables['versionPrefix'], 1)]`), so it increments on each CD run and **resets to 1 when the prefix changes**.
- **The git commit** is appended as build metadata. For .NET it is added automatically to the informational version; for the web app it is passed in as `NEXT_PUBLIC_GIT_SHA`.
- **API and web are versioned independently.** The API version describes the API build; the web version describes the web build. They are not required to match. Compatibility between them is governed by the API's URL version (`/api/v1`), not by these numbers.
- Only the **CD** pipeline's number is a release version. The CI (PR) pipeline appends `-pr` and exists for traceability only.

## Where the version appears

| Surface | API | Web |
|---|---|---|
| Build artifact | `colorlyb-api-0.1.42.zip` | `colorlyb-web-dev-0.1.17.zip` / `colorlyb-web-prod-0.1.17.zip` (built per environment from the same commit, see below) |
| Pipeline run name | `0.1.42` | `0.1.17` |
| Runtime endpoint / UI | `GET /version` (anonymous): `{ "version": "0.1.42", "commit": "a1b2c3d", "environment": "Production", "builtAt": "…" }` | `GET /version.json` (a static route built from the same values) and the app footer / account settings ("v0.1.17"), with the commit on hover |
| Logs | Logged once at startup and as a Serilog property on every event, so Seq can filter by version | Logged on client errors |
| Telemetry | OpenTelemetry resource attribute `service.version` = the version, so every trace and metric in Azure Monitor is tied to a build | Application Insights `application_Version` (if the browser SDK is used) |
| Client → API | n/a | The API client sends `X-Client-Version: 0.1.17`; the API logs it (useful for "which web build produced this request") |
| Git | Tag `api-v0.1.42` on the release commit, created after the prod deploy | Tag `web-v0.1.17` |
| Release notes | Optional GitHub Release per tag with auto-generated notes | Same |

## How it is stamped

**API** (`colorlyb-api`):

- The pipeline passes the build number to the compiler: `dotnet build -p:Version=$(Build.BuildNumber)` and `dotnet publish -p:Version=...`. The SDK also appends `+<commit>` to `InformationalVersion` (source-revision metadata) when source linking is on, which it is by default for a normal git checkout.
- At runtime the app reads it from the assembly:

```csharp
// Features/System/GetVersion.cs — one slice like any other (Query + Handler + Endpoint), anonymous
var info = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
// "0.1.42+a1b2c3d…" → split on '+' for version and commit
```

- `Program.cs` sets `service.version` on the OpenTelemetry resource and adds `Version` to Serilog's enrichers.
- `scripts/version-check.sh <url> <expected>` is called by the pipeline after each deploy: it fetches `/version` and fails the stage if the running version isn't the one just deployed. This catches a deploy that "succeeded" but didn't actually swap the code.

**Web** (`colorlyb-web`):

- The pipeline exports `NEXT_PUBLIC_APP_VERSION=$(Build.BuildNumber)` and `NEXT_PUBLIC_GIT_SHA=$(Build.SourceVersion)` to the build. Next.js inlines `NEXT_PUBLIC_*` values at build time, which is exactly what we want for a version. These values are public, not secrets.
- `package.json`'s `version` is **not** the source of truth (it would drift); keep it at `0.0.0` or generate it from the pipeline value if a tool needs it.
- A tiny `lib/version.ts` exports `{ version, commit }` for the footer, the API client header and error reporting, and a route (`app/version.json/route.ts`) serves the same values so the pipeline's `version-check.sh` can confirm what is deployed.

## Rules

1. **Never reuse or overwrite a version.** A fix is a new build, and the counter guarantees a new number.
2. **Production only deploys a version that already ran on Dev**: the API deploys the same artifact; the web app rebuilds the same commit (because `NEXT_PUBLIC_API_URL` differs per environment), so its version string and its commit are identical.
3. **A release tag is created only after a successful, approved production deploy.** No tag means it didn't ship.
4. **Bumping MAJOR/MINOR is a normal PR** that changes `versionPrefix`; it goes through the same required checks.
5. **Rolling back** means redeploying a previous version's artifact (API and web zips) or re-running the pipeline against the previous tag's commit (web). The rolled-back version shows up in `/version` and in telemetry, so you can see what is live.

## Verify in the setup spike

1. `git push` of tags from the pipeline works with the GitHub service connection's permissions (`persistCredentials`), or use the GitHub API/Release task instead.
2. The .NET SDK appends the commit hash to `InformationalVersion` in the CI environment (needs a full checkout, not a shallow clone without history *(verify)*).
3. Counter behavior when `versionPrefix` changes in a PR that is not yet merged.
