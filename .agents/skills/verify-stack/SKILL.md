---
name: verify-stack
description: Check that the installed .NET SDK and the pinned package versions match what the repo expects
---

Verify the toolchain of colorly-api and report differences only.

1. `dotnet --version` against `global.json` (`sdk.version` is the minimum; `rollForward` is `latestFeature`). The C# Dev Kit also needs SDK 10.0.400 or newer.
2. `dotnet list Colorly.slnx package --outdated` and `--vulnerable --include-transitive`; report packages with a newer major version and any vulnerable one. Versions are pinned only in `Directory.Packages.props`.
3. The Flyway image in `scripts/migrate.sh` and the Meilisearch image in `Colorly.AppHost/Program.cs` against their latest stable tags, if the network is available.
4. Do not change any version; list what could be updated and the risk of each.
