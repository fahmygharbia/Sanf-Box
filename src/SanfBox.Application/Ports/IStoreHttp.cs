namespace SanfBox.Application.Ports;

/// <summary>One answer from a shop, kept whole so an adapter can read its headers as well as its body.</summary>
public sealed record StoreResponse(int StatusCode, string Body, IReadOnlyDictionary<string, string> Headers)
{
    public bool IsSuccess => StatusCode is >= 200 and < 300;

    public string? Header(string name) =>
        Headers.TryGetValue(name, out var value) ? value : null;
}

/// <summary>
/// Plain GET against a shop's public endpoints. An adapter never builds an HttpClient itself, so the
/// whole tool shares one connection pool, one timeout and one user agent.
/// </summary>
public interface IStoreHttp
{
    Task<StoreResponse?> GetAsync(
        string url,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken);

    /// <summary>A JSON POST, used by the vision providers. One HTTP port for every outward call.</summary>
    Task<StoreResponse?> PostAsync(
        string url,
        IReadOnlyDictionary<string, string>? headers,
        string json,
        CancellationToken cancellationToken);
}
