using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;
using Microsoft.Data.SqlClient;

namespace Colorlyb.Api.Features.Recipes;

public sealed record UpdateRecipeCommand : RecipeFields, ICommand
{
    [JsonIgnore] // from the route
    public int Id { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

public sealed class UpdateRecipeValidator : RecipeFieldsValidator<UpdateRecipeCommand>
{
    public UpdateRecipeValidator() => RuleFor(command => command.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class UpdateRecipeHandler
{
    public static async Task<Result<RecipeDto>> Handle(UpdateRecipeCommand command, IDbConnection db, CancellationToken ct)
    {
        var parameters = command.ToParameters();
        parameters.Add("RecipeId", command.Id);
        parameters.Add("UserId", command.UserId);

        int affected;
        try
        {
            affected = await db.QuerySingleAsync<int>(new CommandDefinition(
                "sp_UpdateRecipe", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        }
        catch (SqlException error) when (RecipeData.IsUnknownPaint(error))
        {
            return Result<RecipeDto>.Failure(RecipeData.UnknownPaintError);
        }

        if (affected == 0) // not theirs, removed, or never existed; an Admin gets no edit override
            return Result<RecipeDto>.Failure(RecipeData.NotFound);

        var recipe = await RecipeData.GetAsync(db, command.Id, command.UserId, isAdmin: false, ct);
        return Result<RecipeDto>.Success(recipe!);
    }
}

public sealed class UpdateRecipeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/recipes/{id:int}", async (int id, UpdateRecipeCommand command, ClaimsPrincipal user, IValidator<UpdateRecipeCommand> validator,
                IDbConnection db, CancellationToken ct) =>
            {
                command = command with { Id = id, UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UpdateRecipeHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("UpdateRecipe")
            .WithTags("Recipes")
            .WithSummary("Replace your recipe's name, description and ingredients")
            .Produces<RecipeDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
