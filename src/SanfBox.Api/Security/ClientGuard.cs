namespace SanfBox.Api.Security;

/// <summary>
/// Refuses a state-changing request that did not come from this application's own client. The session cookie
/// is already SameSite=Lax, which stops a cross-site form post from carrying it; this is the second lock, and
/// it is the one that also covers a browser that ignores SameSite. A page on another origin cannot add a
/// custom header to a form post, so a request without it did not come from the screen.
/// </summary>
public static class ClientGuard
{
    public const string HeaderName = "X-Sanf-Client";

    public const string HeaderValue = "web";

    /// <summary>True for a method that changes something, which is the only kind this guard cares about.</summary>
    public static bool IsMutation(string method) =>
        HttpMethods.IsPost(method)
        || HttpMethods.IsPut(method)
        || HttpMethods.IsPatch(method)
        || HttpMethods.IsDelete(method);

    /// <summary>True when the request proves it came from the application's own client.</summary>
    public static bool IsFromClient(HttpRequest request) =>
        request.Headers.TryGetValue(HeaderName, out var value)
        && string.Equals(value.ToString(), HeaderValue, StringComparison.Ordinal);

    /// <summary>Refuses a mutation that cannot prove where it came from. Reads and preflights pass untouched.</summary>
    public static IApplicationBuilder UseClientGuard(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsMutation(context.Request.Method)
                && context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                && !IsFromClient(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(
                    new { error = "الطلب ده مش جاي من الشاشة، فمش هننفذه." },
                    context.RequestAborted).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });
}
