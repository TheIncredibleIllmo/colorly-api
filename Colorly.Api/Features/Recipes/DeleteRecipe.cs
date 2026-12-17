using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Dapper;
using Wolverine;

namespace Colorly.Api.Features.Recipes;

public sealed record DeleteRecipeCommand(int Id, string UserId) : ICommand;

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
        app.MapDelete("/recipes/{id:int}", async (int id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                (await bus.InvokeAsync<Result<Unit>>(new DeleteRecipeCommand(id, user.UserId()), ct)).ToNoContentResult())
            .WithName("DeleteRecipe")
            .WithTags("Recipes")
            .WithSummary("Delete your recipe")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
