---
paths:
  - "Colorly.Api/**/*.cs"
---

# API slices

Design: `docs/architecture/backend-architecture.md`. One use case is one file in `Colorly.Api/Features/{Area}/{UseCase}.cs`, holding its message, validator, handler and endpoint.

- **Message:** a `sealed record` that implements `ICommand` (changes state) or `IQuery` (never does). The caller's id comes from the token (`user.UserId()`), never from the request; mark such a property `[JsonIgnore]`.
- **Validator:** FluentValidation only (`AbstractValidator<T>`). Wolverine runs it before the handler; do not validate by hand in the handler.
- **Handler:** a `static class {UseCase}Handler` with `Handle(message, services..., CancellationToken)`. One handler per message. It returns `Result<T>`, never throws for an expected failure (`Error.NotFound`, `Error.Conflict`, ...).
- **Endpoint:** a class that implements `IEndpoint`, `IUserEndpoint` (signed-in caller) or `IAdminEndpoint` (Admin role). It does no business logic: it builds the message and calls `bus.InvokeAsync<Result<T>>(message, ct)`, then `.ToHttpResult()`. Use `TypedResults`, `.WithName`, `.WithTags`, `.WithSummary` and `.Produces...` for the OpenAPI document.
- Dispatch with `InvokeAsync`; never `PublishAsync` a message that has a `Result` handler.
- `Common/` holds only what two or more slices use. Do not move code there for one slice.
- Every new route needs an integration test in `tests/Colorly.Api.IntegrationTests/Api/`, and every new validator needs a unit test in `tests/Colorly.Api.Tests/Features/`.
