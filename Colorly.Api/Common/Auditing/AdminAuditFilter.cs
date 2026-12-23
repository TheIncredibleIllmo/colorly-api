using System.Data;
using Colorly.Api.Common.Identity;
using Dapper;

namespace Colorly.Api.Common.Auditing;

/// <summary>
/// Records every Admin change (who, which action, on what address, with what result) in AdminAuditLog. Reads are not recorded,
/// and neither is the body or the query string: they can hold personal data. See docs/workflows/admin.md.
/// </summary>
public sealed class AdminAuditFilter(ILogger<AdminAuditFilter> logger) : IEndpointFilter
{
    private const int TimeoutSeconds = 5;
    private const int MaxPath = 256;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
            return await next(context);

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            await RecordAsync(http, StatusCodes.Status500InternalServerError);
            throw;
        }

        await RecordAsync(http, (result as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK);
        return result;
    }

    /// <summary>The change already happened, so a failure to record it is logged and does not turn the answer into an error.</summary>
    private async Task RecordAsync(HttpContext http, int status)
    {
        var action = http.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? http.Request.Method;
        var path = http.Request.Path.Value ?? "";
        try
        {
            // Not the request's token: closing the browser must not skip the record.
            await http.RequestServices.GetRequiredService<IDbConnection>().ExecuteAsync(new CommandDefinition(
                "sp_RecordAdminAction",
                new
                {
                    UserId = http.User.UserId(),
                    Action = action,
                    Path = path.Length > MaxPath ? path[..MaxPath] : path,
                    StatusCode = (short)status,
                },
                commandType: CommandType.StoredProcedure, commandTimeout: TimeoutSeconds, cancellationToken: CancellationToken.None));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The Admin action {Action} ({Status}) could not be recorded in the audit log", action, status);
        }
    }
}
