using System.Reflection;
using FluentValidation;
using FluentValidation.Results;

namespace Colorlyb.Api.Common.Cqrs;

/// <summary>
/// An endpoint validates its message before it calls the handler:
/// <c>await validator.ProblemIfInvalidAsync(query, ct) ?? (await Handler.Handle(query, ...)).ToHttpResult()</c>.
/// </summary>
public static class Validation
{
    /// <summary>The 400 response listing every failed rule by property, or null when the message is valid.</summary>
    public static async Task<IResult?> ProblemIfInvalidAsync<T>(this IValidator<T> validator, T message, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(message, ct);
        return result.IsValid ? null : ToProblem(result.Errors);
    }

    private static IResult ToProblem(IEnumerable<ValidationFailure> failures) =>
        TypedResults.ValidationProblem(failures
            .GroupBy(failure => failure.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).ToArray()));

    /// <summary>
    /// Registers every validator in the assembly as a singleton under each <see cref="IValidator{T}"/> it implements.
    /// Validators hold no state, and what they take (TimeProvider) is a singleton too.
    /// </summary>
    public static IServiceCollection AddValidators(this IServiceCollection services, Assembly assembly)
    {
        var validators = assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false });
        foreach (var type in validators)
        {
            var implemented = type.GetInterfaces()
                .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IValidator<>));
            foreach (var contract in implemented)
                services.AddSingleton(contract, type);
        }
        return services;
    }
}
