using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Users;

/// <summary>The language the caller chose, kept so the app can open in it on another device.</summary>
public sealed record SetPreferredLocaleCommand(string Locale) : ICommand
{
    [JsonIgnore]
    public string UserId { get; init; } = "";
}

public sealed class SetPreferredLocaleValidator : AbstractValidator<SetPreferredLocaleCommand>
{
    public static readonly string[] Locales = ["en", "es"];

    public SetPreferredLocaleValidator() =>
        RuleFor(command => command.Locale).NotEmpty().Must(locale => Locales.Contains(locale)).WithMessage("The language must be 'en' or 'es'.")
            .OverridePropertyName("locale");
}

public static class SetPreferredLocaleHandler
{
    public static async Task<Result<Unit>> Handle(SetPreferredLocaleCommand command, IDbConnection db, CancellationToken ct)
    {
        var changed = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_SetPreferredLocale", new { command.UserId, command.Locale },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return changed > 0
            ? Result<Unit>.Success(default)
            : Result<Unit>.Failure(Error.NotFound("User.NotFound", "The user does not exist."));
    }
}

public sealed class SetPreferredLocaleEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPatch("/users/me/locale", async (SetPreferredLocaleCommand body, ClaimsPrincipal user, IValidator<SetPreferredLocaleCommand> validator,
                IDbConnection db, CancellationToken ct) =>
            {
                var command = body with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await SetPreferredLocaleHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("SetPreferredLocale")
            .WithTags("Users")
            .WithSummary("Save your language ('en' or 'es')")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
