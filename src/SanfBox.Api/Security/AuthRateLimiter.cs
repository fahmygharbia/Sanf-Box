using System.Collections.Concurrent;

namespace SanfBox.Api.Security;

/// <summary>
/// A ceiling on how often one address may try the sign-in, forgot and reset routes. Those three are the only
/// routes a stranger can reach without a session, so they are the only ones worth counting: without a ceiling
/// a password can be guessed as fast as the network allows.
/// </summary>
public sealed class AuthRateLimiter
{
    /// <summary>How many attempts one address may make inside the window.</summary>
    public const int Limit = 10;

    /// <summary>The window itself.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public AuthRateLimiter(TimeProvider clock) => _clock = clock;

    /// <summary>True when this attempt may proceed. The window starts at the first attempt and does not slide.</summary>
    public bool Allow(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var now = _clock.GetUtcNow();
        var entry = _entries.GetOrAdd(key, _ => new Entry(now));

        lock (entry)
        {
            if (now - entry.StartedAt >= Window)
            {
                entry.StartedAt = now;
                entry.Count = 0;
            }

            if (entry.Count >= Limit)
            {
                return false;
            }

            entry.Count++;
            return true;
        }
    }

    /// <summary>Seconds until this address may try again, for the Retry-After header.</summary>
    public int RetryAfterSeconds(string key)
    {
        if (!_entries.TryGetValue(key, out var entry))
        {
            return 0;
        }

        lock (entry)
        {
            var left = Window - (_clock.GetUtcNow() - entry.StartedAt);
            return left <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(left.TotalSeconds);
        }
    }

    private sealed class Entry
    {
        public Entry(DateTimeOffset startedAt)
        {
            StartedAt = startedAt;
        }

        public DateTimeOffset StartedAt { get; set; }

        public int Count { get; set; }
    }
}

/// <summary>Applies the limiter to the three routes a stranger can reach without a session.</summary>
public static class AuthRateLimit
{
    private static readonly string[] Guarded =
    [
        "/api/auth/sign-in",
        "/api/auth/forgot",
        "/api/auth/reset",
    ];

    public static IApplicationBuilder UseAuthRateLimit(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path.Value ?? string.Empty;
            if (!HttpMethods.IsPost(context.Request.Method)
                || !Guarded.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var limiter = context.RequestServices.GetRequiredService<AuthRateLimiter>();
            var key = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!limiter.Allow(key))
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(key).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await context.Response.WriteAsJsonAsync(
                    new { error = "محاولات كتير في وقت قصير. استنى دقيقة وجرب تاني." },
                    context.RequestAborted).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });
}
