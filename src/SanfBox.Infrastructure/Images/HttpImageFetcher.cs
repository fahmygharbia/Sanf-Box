using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Images;

/// <summary>Downloads one picture, with a size ceiling and a failure that stays quiet.</summary>
public sealed class HttpImageFetcher : IImageFetcher
{
    private const int MaxBytes = 12 * 1024 * 1024;
    private readonly HttpClient _http;

    public HttpImageFetcher(HttpClient http) => _http = http;

    public async Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            if (response.Content.Headers.ContentLength is { } length && length > MaxBytes)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return bytes.Length == 0 || bytes.Length > MaxBytes ? null : bytes;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
