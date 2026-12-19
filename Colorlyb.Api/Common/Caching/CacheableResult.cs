using System.Security.Cryptography;
using System.Text.Json;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Colorlyb.Api.Common.Caching;

public static class CacheableResultExtensions
{
    /// <summary>
    /// The success body as JSON with an ETag, so a repeat request is a 304 with no body. An anonymous response may be
    /// reused by browsers and a CDN for a short time; a signed-in one can carry that user's flags and is always revalidated.
    /// </summary>
    public static IResult ToCacheableHttpResult<T>(this Result<T> result, bool isPersonal) =>
        result.IsSuccess ? new CacheableJsonResult<T>(result.Value!, isPersonal) : result.ToHttpResult();
}

internal sealed class CacheableJsonResult<T>(T value, bool isPersonal) : IResult
{
    public async Task ExecuteAsync(HttpContext http)
    {
        var json = http.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var body = JsonSerializer.SerializeToUtf8Bytes(value, json);
        var etag = new EntityTagHeaderValue($"\"{Convert.ToBase64String(SHA256.HashData(body), 0, 12)}\"", isWeak: true);

        var seconds = http.RequestServices.GetRequiredService<IOptions<CatalogCacheOptions>>().Value.BrowserSeconds;
        var headers = http.Response.GetTypedHeaders();
        headers.ETag = etag;
        headers.CacheControl = isPersonal
            ? new CacheControlHeaderValue { Private = true, NoCache = true }
            : new CacheControlHeaderValue
            {
                Public = true,
                MaxAge = TimeSpan.FromSeconds(seconds),
                // Reuse a stale copy for a few minutes while the browser or CDN fetches a fresh one.
                Extensions = { new NameValueHeaderValue("stale-while-revalidate", "300") }
            };
        http.Response.Headers.Vary = HeaderNames.Authorization;

        if (http.Request.GetTypedHeaders().IfNoneMatch.Any(tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(etag, useStrongComparison: false)))
        {
            http.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        http.Response.ContentType = "application/json; charset=utf-8";
        http.Response.ContentLength = body.Length;
        await http.Response.Body.WriteAsync(body, http.RequestAborted);
    }
}
