using Microsoft.AspNetCore.Http;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Servers.Http;

namespace AmmoGraph.ClientApi;

[Injectable(InjectionType.Singleton)]
public sealed class ReferenceHttpListener(ReferenceDatasetService datasets, SaveServer saves) : IHttpListener
{
    private const string Prefix = "/ammograph/client/";
    public const string Route = Prefix + "v1/reference";

    // Match only the reference endpoint family. All unrelated game and web routes
    // continue through their existing listeners.
    public bool CanHandle(HttpContext context)
    {
        var path = context.Request.Path.Value;
        if (path is null || !path.StartsWith(Prefix, StringComparison.Ordinal) || !path.EndsWith("/reference", StringComparison.Ordinal))
            return false;
        int length = path.Length - Prefix.Length - "/reference".Length;
        if (length is < 1 or > 12)
            return false;
        var version = path.AsSpan(Prefix.Length, length);
        return version[0] == 'v' && !version.Contains('/');
    }

    public async Task HandleAsync(MongoId sessionId, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "private, no-cache";
        if (!HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.Headers.Allow = "GET";
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }
        if (sessionId.IsEmpty || !saves.ProfileExists(sessionId))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        if (context.Request.Path.Value != Route)
        {
            context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            return;
        }
        var locale = context.Request.Query["locale"].ToString();
        if (locale.Length > 24)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        var payload = datasets.Get(locale);
        if (payload is null)
        {
            context.Response.Headers.RetryAfter = "2";
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        string tag = "\"" + payload.Revision + "\"";
        context.Response.Headers.ETag = tag;
        if (context.Request.GetTypedHeaders().IfNoneMatch?.Any(value => value.Tag == tag) == true)
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength = payload.Body.Length;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.RequestAborted);
        await context.Response.Body.WriteAsync(payload.Body, lifetime.Token);
    }
}
