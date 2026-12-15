using System.Globalization;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;

namespace SanfBox.Infrastructure.Telegram;

/// <summary>
/// Reads the channel's first preview page and returns the newest post id. That is the whole signal: a
/// channel that has published since the cached pull has a higher id, and one that has not has the same
/// id, so the cached files can be handed over without a pull and without a model call.
/// </summary>
public sealed class TelegramSignalProbe : ISupplierSignalProbe
{
    private readonly HttpClient _http;
    private readonly TelegramOptions _options;

    public TelegramSignalProbe(HttpClient http, TelegramOptions options)
    {
        _http = http;
        _options = options;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(_options.UserAgent);
        _http.Timeout = TimeSpan.FromSeconds(_options.RequestTimeoutSeconds);
    }

    public async Task<string?> ForChannelAsync(ChannelHandle handle, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(new Uri(handle.PreviewUrl), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var posts = TelegramPreviewParser.ParsePosts(html, handle);
            return posts.Count == 0 ? null : posts.Max(post => post.Id).ToString(CultureInfo.InvariantCulture);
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
