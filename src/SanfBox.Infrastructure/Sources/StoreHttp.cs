using System.Collections.Frozen;
using System.Net;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Sources;

/// <summary>
/// One HttpClient for every shop read, with a plain browser user agent and no cookies. Redirects are followed
/// by hand rather than by the handler, because every hop is an address a stranger chose: each one goes through
/// <see cref="EgressGuard"/> like the first, and a body larger than the guard allows is not read at all.
/// </summary>
public sealed class StoreHttp : IStoreHttp, IDisposable
{
    private readonly HttpClient _client;
    private readonly Func<Uri, CancellationToken, Task<string?>> _validate;

    public StoreHttp(HttpClient? client = null)
        : this(client, null)
    {
    }

    /// <summary>
    /// The production constructor above always validates with <see cref="EgressGuard"/>. This overload exists so
    /// a test can drive the redirect and credential rules against a server on this machine, which the guard
    /// refuses by design; it never changes what the running tool does.
    /// </summary>
    public StoreHttp(HttpClient? client, Func<Uri, CancellationToken, Task<string?>>? validate)
    {
        _validate = validate ?? EgressGuard.RefuseAsync;
        // The socket is opened by the guard, not by the handler: the address that was validated is the address
        // that gets connected to, and a name that answers differently on a second lookup never gets a second
        // lookup. The request keeps its own host, so the Host header and TLS SNI are still the shop's.
        _client = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,

            // A proxy would resolve the destination itself, which walks around the address this guard pinned.
            // This fetcher reads shop pages directly or not at all.
            UseProxy = false,
            ConnectCallback = new GuardedConnection().ConnectAsync,
        });
        _client.Timeout = TimeSpan.FromSeconds(30);
        if (!_client.DefaultRequestHeaders.Contains("User-Agent"))
        {
            _client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        }

        if (!_client.DefaultRequestHeaders.Contains("Accept-Language"))
        {
            _client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "ar,en;q=0.8");
        }
    }

    public Task<StoreResponse?> GetAsync(
        string url,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, url, headers, content: null, cancellationToken);

    public Task<StoreResponse?> PostAsync(
        string url,
        IReadOnlyDictionary<string, string>? headers,
        string json,
        CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, url, headers, () => new StringContent(json, System.Text.Encoding.UTF8, "application/json"), cancellationToken);

    /// <summary>
    /// One request, with every hop checked. Answers null for a refused address, a refused redirect, a body over
    /// the limit, a transport failure or a timeout: from the caller's side those are all "this source did not
    /// answer", and none of them may be turned into a pack row.
    /// </summary>
    private async Task<StoreResponse?> SendAsync(
        HttpMethod method,
        string url,
        IReadOnlyDictionary<string, string>? headers,
        Func<HttpContent>? content,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address))
        {
            return null;
        }

        // The origin the caller meant to talk to. A credential belongs to that origin and to nothing else.
        var origin = Origin(address);
        var carriesCredentials = headers is not null && headers.Keys.Any(IsSensitive);

        for (var hop = 0; hop <= EgressGuard.MaxRedirects; hop++)
        {
            if (await _validate(address, cancellationToken).ConfigureAwait(false) is not null)
            {
                return null;
            }

            var sameOrigin = string.Equals(Origin(address), origin, StringComparison.OrdinalIgnoreCase);

            // A hop that would send a token anywhere but the origin it was issued for is refused outright. The
            // origin includes the scheme, so a downgrade from https to http is a different origin too, and a
            // token is never sent in clear text by a redirect.
            if (carriesCredentials && !sameOrigin)
            {
                return null;
            }

            using var request = new HttpRequestMessage(method, address);
            if (content is not null)
            {
                request.Content = content();
            }

            if (headers is not null)
            {
                foreach (var (name, value) in headers)
                {
                    if (carriesCredentials && !sameOrigin && IsSensitive(name))
                    {
                        continue;
                    }

                    request.Headers.TryAddWithoutValidation(name, value);
                }
            }

            HttpResponseMessage response;
            try
            {
                response = await _client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            using (response)
            {
                if (IsRedirect(response.StatusCode) && response.Headers.Location is { } location)
                {
                    // A relative Location resolves against the hop that sent it, and the next hop is checked
                    // from scratch, so a redirect cannot walk into the private network.
                    address = location.IsAbsoluteUri ? location : new Uri(address, location);
                    continue;
                }

                var body = await ReadCappedAsync(response, cancellationToken).ConfigureAwait(false);
                if (body is null)
                {
                    return null;
                }

                var received = response.Headers
                    .Concat(response.Content.Headers)
                    .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => string.Join(",", group.SelectMany(h => h.Value)), StringComparer.OrdinalIgnoreCase);
                return new StoreResponse((int)response.StatusCode, body, received.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
            }
        }

        // More redirects than a shop page ever needs.
        return null;
    }

    /// <summary>The body, or null when it is larger than the guard allows. Read in pieces so a huge page is
    /// refused rather than held in memory in full.</summary>
    private static async Task<string?> ReadCappedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > EgressGuard.MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Scheme, host and port: what a credential is bound to.</summary>
    private static string Origin(Uri address) =>
        address.Scheme + "://" + address.Host.ToLowerInvariant() + ":" + address.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Headers that carry a credential. None of them may leave the origin they were issued for.</summary>
    private static bool IsSensitive(string name) =>
        name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Cookie", StringComparison.OrdinalIgnoreCase)
        || name.Equals("X-Api-Key", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Api-Key", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Ocp-Apim-Subscription-Key", StringComparison.OrdinalIgnoreCase)
        || name.Equals("X-Auth-Token", StringComparison.OrdinalIgnoreCase);

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    public void Dispose() => _client.Dispose();
}
