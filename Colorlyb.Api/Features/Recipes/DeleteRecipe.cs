using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Recipes;

public sealed record DeleteRecipeCommand(int Id, string UserId) : ICommand;

public sealed class DeleteRecipeValidator : AbstractValidator<DeleteRecipeCommand>
{
    public DeleteRecipeValidator() => RuleFor(message => message.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class DeleteRecipeHandler
{
    public static async Task<Result<Unit>> Handle(DeleteRecipeCommand command, IDbConnection db, CancellationToken ct)
    {
        var affected = await db.QuerySingleAsync<int>(new CommandDefinition(
            "sp_DeleteRecipe", new { RecipeId = command.Id, command.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return affected == 0 ? Result<Unit>.Failure(RecipeData.NotFound) : Result<Unit>.Success(default);
    }
}

public sealed class DeleteRecipeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("/recipes/{id:int}", async (int id, ClaimsPrincipal user, IValidator<DeleteRecipeCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                var command = new DeleteRecipeCommand(id, user.UserId());
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await DeleteRecipeHandler.Handle(command, db, ct)).ToNoContentResult();
            })
            .WithName("DeleteRecipe")
            .WithTags("Recipes")
            .WithSummary("Delete your recipe")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}
