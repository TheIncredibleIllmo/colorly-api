---
trigger: glob
globs: **/Colorly.Api/**/*.cs
---

# API slices

Design: `docs/architecture/backend-architecture.md`. One use case is one file in `Colorly.Api/Features/{Area}/{UseCase}.cs`, holding its message, validator, handler and endpoint.

- **Message:** a `sealed record` that implements `ICommand` (changes state) or `IQuery` (never does). The caller's id comes from the token (`user.UserId()`), never from the request; mark such a property `[JsonIgnore]`.
- **Validator:** FluentValidation only (`AbstractValidator<T>`), registered automatically by `AddValidators`. The endpoint takes `IValidator<T>` and runs it first; do not validate input shape by hand in the handler.
- **Handler:** a `static class {UseCase}Handler` with `Handle(message, services..., CancellationToken)`. One handler per message. It returns `Result<T>`, never throws for an expected failure (`Error.NotFound`, `Error.Conflict`, ...).
- **Endpoint:** a class that implements `IEndpoint`, `IUserEndpoint` (signed-in caller) or `IAdminEndpoint` (Admin role). It does no business logic: its lambda takes the handler's services as parameters, builds the message, then `await validator.ProblemIfInvalidAsync(message, ct) ?? (await {UseCase}Handler.Handle(message, services..., ct)).ToHttpResult()` (drop the validator part when there is none). Use `TypedResults`, `.WithName`, `.WithTags`, `.WithSummary` and `.Produces...` for the OpenAPI document.
- No mediator or message bus: endpoints call their handler directly, and a handler never calls another slice's handler. Queue messages go through a small sender class around `ServiceBusSender` (see `Features/Admin/CatalogImportSender.cs`). The architecture tests in `tests/Colorly.Api.Tests/Architecture/` check these rules.
- `Common/` holds only what two or more slices use. Do not move code there for one slice.
- Every new route needs an integration test in `tests/Colorly.Api.IntegrationTests/Api/`, and every new validator needs a unit test in `tests/Colorly.Api.Tests/Features/`.
