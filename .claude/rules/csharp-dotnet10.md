---
paths:
  - "**/*.cs"
  - "**/*.csproj"
  - "**/Directory.*.props"
---

# C# 14 / .NET 10

The projects target `net10.0`; `LangVersion` is left at its default (C# 14). Nullable and implicit usings are on.

- Use the current idiom over the legacy one: collection expressions (`[]`, `[.. items]`), primary constructors, `required` and `init`, records for messages and DTOs, file-scoped namespaces, pattern matching.
- Seal classes that are not meant to be inherited (`sealed class`, `sealed record`).
- Flow a `CancellationToken` from the endpoint down to every Dapper `CommandDefinition` and every awaited call.
- Time comes from an injected `TimeProvider`; never `DateTime.UtcNow` or `DateTimeOffset.UtcNow`. Tests use a fake `TimeProvider`.
- No `async void`; no `.Result` or `.Wait()` on tasks.
- No unused `using` directives: IDE0005 is a build warning, and `-warnaserror` makes it an error. `dotnet format style --diagnostics IDE0005` removes them.
- Package versions live only in `Directory.Packages.props`; a `.csproj` references a package with no `Version`.
- Run `./scripts/build.sh` before a commit: it builds with warnings as errors and checks the formatting.
