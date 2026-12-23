using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;
using Microsoft.Data.SqlClient;

namespace Colorly.Api.Features.Recipes;

public sealed record CreateRecipeCommand : RecipeFields, ICommand
{
    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

public sealed class CreateRecipeValidator : RecipeFieldsValidator<CreateRecipeCommand>;

public static class CreateRecipeHandler
{
    public static async Task<Result<RecipeDto>> Handle(CreateRecipeCommand command, IDbConnection db, CancellationToken ct)
    {
        var parameters = command.ToParameters();
        parameters.Add("UserId", command.UserId);
        parameters.Add("MaxRows", PersonalLimits.Recipes);
        parameters.Add("RecipeId", dbType: DbType.Int32, direction: ParameterDirection.Output);

        try
        {
            await db.ExecuteAsync(new CommandDefinition(
                "sp_CreatePaintRecipe", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }
        catch (SqlException error) when (RecipeData.IsUnknownPaint(error))
        {
            return Result<RecipeDto>.Failure(RecipeData.UnknownPaintError);
        }

        if (parameters.Get<int?>("RecipeId") is not { } recipeId)
            return Result<RecipeDto>.Failure(PersonalLimits.Reached("Recipes", PersonalLimits.Recipes));

        var recipe = await RecipeData.GetAsync(db, recipeId, command.UserId, isAdmin: false, ct);
        return Result<RecipeDto>.Success(recipe!);
    }
}

public sealed class CreateRecipeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/recipes", async (CreateRecipeCommand command, ClaimsPrincipal user, IValidator<CreateRecipeCommand> validator,
                IDbConnection db, CancellationToken ct) =>
            {
                command = command with { UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CreateRecipeHandler.Handle(command, db, ct)).ToHttpResult(StatusCodes.Status201Created);
            })
            .WithName("CreateRecipe")
            .WithTags("Recipes")
            .WithSummary("Create a recipe (private to you)")
            .Produces<RecipeDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();
}
