---
name: new-slice
description: Scaffold a vertical slice for the API: one file in Colorlyb.Api/Features with its message, validator, handler and endpoint, plus its unit test and integration test. Use when adding an endpoint or use case.
---

# New vertical slice

Read `docs/architecture/backend-architecture.md` and one similar slice first (`Features/Paints/MatchColor.cs` for a query, `Features/Paints/CreatePaint.cs` for a command).

1. File: `Colorlyb.Api/Features/{Area}/{UseCase}.cs`, namespace `Colorlyb.Api.Features.{Area}`. One file holds, in this order:
   - the message: `public sealed record {UseCase}Command : ICommand` (or `{UseCase}Query : IQuery`);
   - `{UseCase}Validator : AbstractValidator<...>` when the message has input to check;
   - `public static class {UseCase}Handler` with `public static async Task<Result<T>> Handle(message, IDbConnection db, ..., CancellationToken ct)` calling a stored procedure through Dapper;
   - `{UseCase}Endpoint : IEndpoint` (`IUserEndpoint` for the caller's own data, `IAdminEndpoint` for Admin routes) that maps the route with a lambda taking the handler's services (and `IValidator<T>` when there is a validator), runs `await validator.ProblemIfInvalidAsync(message, ct) ?? (await {UseCase}Handler.Handle(message, ..., ct)).ToHttpResult()`, with `.WithName`, `.WithTags`, `.WithSummary` and `.Produces...`.
2. The caller's id is `user.UserId()` from the token, set on the message and marked `[JsonIgnore]`; never read it from the body or the query string.
3. A new stored procedure goes through the `new-repeatable-sproc` skill; a schema change through `new-migration`.
4. Tests, both required:
   - unit: `tests/Colorlyb.Api.Tests/Features/{Area}/{UseCase}Tests.cs` for the validator (`FluentValidation.TestHelper`), and for any pure logic;
   - integration: `tests/Colorlyb.Api.IntegrationTests/Api/{Area}Tests.cs` for the route, with a real SQL Server.
5. Update the file list in `docs/architecture/backend-architecture.md` and the workflow doc in `docs/workflows/` if the behaviour is user-facing.
6. Run `./scripts/build.sh` and `./scripts/test.sh`, then use the `cqrs-reviewer` agent on the result.
