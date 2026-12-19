using System.Reflection;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Results;
using FluentValidation;
using NetArchTest.Rules;

namespace Colorlyb.Api.Tests.Architecture;

/// <summary>
/// The vertical-slice rules from docs/architecture/backend-architecture.md, checked against the compiled API so a
/// change that breaks one fails the build. See docs/testing/testing-strategy.md ("Architectural tests").
/// </summary>
public sealed class SliceRulesTests
{
    private static readonly Assembly Api = typeof(IEndpoint).Assembly;
    private const string Features = "Colorlyb.Api.Features";

    private static readonly string[] Areas = [.. Api.GetTypes()
        .Select(type => type.Namespace)
        .OfType<string>()
        .Where(name => name.StartsWith(Features + ".", StringComparison.Ordinal))
        .Distinct()
        .Order()];

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        string.Join(", ", result.FailingTypes?.Select(type => type.FullName) ?? []);

    [Fact]
    public void Feature_areas_do_not_depend_on_each_other()
    {
        Assert.NotEmpty(Areas);
        foreach (var area in Areas)
        {
            var result = Types.InAssembly(Api)
                .That().ResideInNamespace(area)
                .ShouldNot().HaveDependencyOnAny([.. Areas.Where(other => other != area)])
                .GetResult();

            Assert.True(result.IsSuccessful, $"{area} uses another feature area (move what both need to Common/): {Describe(result)}");
        }
    }

    [Fact]
    public void Common_does_not_depend_on_a_feature_area()
    {
        var result = Types.InAssembly(Api)
            .That().ResideInNamespaceMatching(@"^Colorlyb\.Api\.Common(\.|$)")
            .ShouldNot().HaveDependencyOnAny(Features)
            .GetResult();

        Assert.True(result.IsSuccessful, $"Common/ uses a slice: {Describe(result)}");
    }

    [Fact]
    public void No_mediator_or_message_bus_library()
    {
        var result = Types.InAssembly(Api)
            .ShouldNot().HaveDependencyOnAny("Wolverine", "JasperFx", "MediatR", "Mediator")
            .GetResult();

        Assert.True(result.IsSuccessful, $"Endpoints call their handlers directly: {Describe(result)}");
    }

    [Fact]
    public void Handlers_are_static_and_return_a_result()
    {
        var handlers = Api.GetTypes()
            .Where(type => type.Namespace?.StartsWith(Features, StringComparison.Ordinal) == true
                && type.Name.EndsWith("Handler", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(handlers);

        foreach (var handler in handlers)
        {
            Assert.True(handler is { IsAbstract: true, IsSealed: true }, $"{handler.Name} is not a static class");

            var handles = handler.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method => method.Name == "Handle").ToList();
            Assert.True(handles.Count == 1, $"{handler.Name} has {handles.Count} public Handle methods; it needs one");
            Assert.True(ReturnsResult(handles[0].ReturnType), $"{handler.Name}.Handle returns {handles[0].ReturnType.Name}, not Result<T>");
        }
    }

    private static bool ReturnsResult(Type type)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            type = type.GetGenericArguments()[0];
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Result<>);
    }

    [Fact]
    public void Handlers_do_not_use_http_types()
    {
        // HTTP stays in the endpoint: a handler takes a message and services, so it reads the same from any caller.
        var result = Types.InAssembly(Api)
            .That().ResideInNamespaceMatching(@"^Colorlyb\.Api\.Features\.").And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Routing", "System.Security.Claims")
            .GetResult();

        Assert.True(result.IsSuccessful, $"Handlers that use HTTP types: {Describe(result)}");
    }

    [Fact]
    public void Endpoint_classes_implement_IEndpoint()
    {
        // MapEndpoints finds routes by IEndpoint; a class that forgets it never gets its route mapped.
        var result = Types.InAssembly(Api)
            .That().HaveNameEndingWith("Endpoint").And().AreClasses()
            .Should().ImplementInterface(typeof(IEndpoint))
            .GetResult();

        Assert.True(result.IsSuccessful, $"Not mapped: {Describe(result)}");
    }

    [Theory]
    [InlineData(typeof(ICommand), "Command")]
    [InlineData(typeof(IQuery), "Query")]
    public void Messages_are_sealed_and_named_for_what_they_are(Type marker, string suffix)
    {
        // Reflection, not NetArchTest: a query can get its marker from a base record (PaintFilter).
        var messages = Api.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && marker.IsAssignableFrom(type)).ToList();
        Assert.NotEmpty(messages);
        Assert.All(messages, message =>
        {
            Assert.True(message.IsSealed, $"{message.Name} is not sealed");
            Assert.EndsWith(suffix, message.Name, StringComparison.Ordinal);
        });

        var named = Api.GetTypes().Where(type => type.Namespace?.StartsWith(Features + ".", StringComparison.Ordinal) == true
            && !type.IsNested && type.Name.EndsWith(suffix, StringComparison.Ordinal));
        Assert.All(named, message => Assert.True(marker.IsAssignableFrom(message), $"{message.Name} does not implement {marker.Name}"));
    }

    [Fact]
    public void Every_validator_is_run_by_an_endpoint()
    {
        // Nothing runs a validator on its own: the endpoint takes IValidator<T> and calls ProblemIfInvalidAsync.
        // A validator no endpoint asks for would silently let invalid input through.
        var validated = Api.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(type => type.GetInterfaces())
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IValidator<>))
            .Distinct()
            .ToList();
        Assert.NotEmpty(validated);

        var takenByEndpoints = Api.GetTypes()
            .Where(type => typeof(IEndpoint).IsAssignableFrom(Outermost(type)))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .SelectMany(method => method.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .ToHashSet();

        var unused = validated.Where(contract => !takenByEndpoints.Contains(contract)).Select(contract => contract.GetGenericArguments()[0].Name);
        Assert.Empty(unused);
    }

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
