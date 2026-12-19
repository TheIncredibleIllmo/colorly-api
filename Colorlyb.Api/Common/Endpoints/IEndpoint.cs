namespace Colorlyb.Api.Common.Endpoints;

/// <summary>A slice's route, relative to /api/v{version}. Found and mapped at startup.</summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}

/// <summary>A route for any signed-in user. It acts on the caller's own data: take the user id from the token.</summary>
public interface IUserEndpoint : IEndpoint;

/// <summary>An Admin-only route: it requires a signed-in user with the Admin app role.</summary>
public interface IAdminEndpoint : IEndpoint;
