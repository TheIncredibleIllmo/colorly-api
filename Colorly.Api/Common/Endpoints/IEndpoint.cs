namespace Colorly.Api.Common.Endpoints;

/// <summary>A slice's route, relative to /api/v{version}. Found and mapped at startup.</summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}

/// <summary>
/// An Admin-only route. Until authentication exists these are mapped in Development only, so a deployed API
/// cannot expose them.
/// </summary>
public interface IAdminEndpoint : IEndpoint;
