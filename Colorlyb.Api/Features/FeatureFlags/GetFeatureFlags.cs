using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.FeatureFlags;
using Colorlyb.Api.Common.Results;
using Microsoft.FeatureManagement;

namespace Colorlyb.Api.Features.FeatureFlags;

public sealed record GetFeatureFlagsQuery : IQuery;

public static class GetFeatureFlagsHandler
{
    /// <summary>Each known flag, evaluated. A flag nobody has set is off.</summary>
    public static async Task<Result<IReadOnlyDictionary<string, bool>>> Handle(
        GetFeatureFlagsQuery query, IFeatureManager features, CancellationToken ct)
    {
        var flags = new Dictionary<string, bool>();
        foreach (var name in Flags.Names)
            flags[name] = await features.IsEnabledAsync(name, ct);

        return Result<IReadOnlyDictionary<string, bool>>.Success(flags);
    }
}

/// <summary>Open to anyone: the web app asks before it knows who is signed in. Names and on/off only, no settings.</summary>
public sealed class GetFeatureFlagsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/feature-flags", async (IFeatureManager features, CancellationToken ct) =>
                (await GetFeatureFlagsHandler.Handle(new GetFeatureFlagsQuery(), features, ct)).ToHttpResult())
            .WithName("GetFeatureFlags")
            .WithTags("System")
            .WithSummary("The feature flags the web app reads, already evaluated")
            .Produces<IReadOnlyDictionary<string, bool>>();
}
