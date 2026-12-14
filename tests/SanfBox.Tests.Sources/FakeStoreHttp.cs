using SanfBox.Application.Ports;

namespace SanfBox.Tests.Sources;

/// <summary>A shop that answers from a table, so an adapter's pagination can be walked without a network.</summary>
internal sealed class FakeStoreHttp : IStoreHttp
{
    private readonly Dictionary<string, StoreResponse> _responses = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Requested { get; } = [];

    public FakeStoreHttp Answers(string url, string body, int status = 200, IReadOnlyDictionary<string, string>? headers = null)
    {
        _responses[url] = new StoreResponse(status, body, headers ?? new Dictionary<string, string>());
        return this;
    }

    public Task<StoreResponse?> GetAsync(string url, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken)
    {
        Requested.Add(url);
        return Task.FromResult(_responses.TryGetValue(url, out var response) ? response : null);
    }
}
