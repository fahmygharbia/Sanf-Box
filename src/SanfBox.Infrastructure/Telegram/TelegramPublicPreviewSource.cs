using System.Net;
using System.Text.RegularExpressions;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Telegram;

/// <summary>
/// Reads a public channel through t.me/s, which needs no account and no login. A private channel has
/// no preview, so it is reported as private rather than as a failure.
/// </summary>
public sealed partial class TelegramPublicPreviewSource : IChannelSource
{
    private readonly HttpClient _http;
    private readonly TelegramOptions _options;

    public TelegramPublicPreviewSource(HttpClient http, TelegramOptions options)
    {
        _http = http;
        _options = options;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(_options.UserAgent);
        _http.Timeout = TimeSpan.FromSeconds(_options.RequestTimeoutSeconds);
    }

    public string Name => "telegram";

    public async Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken)
    {
        var (status, html) = await GetAsync(handle.PreviewUrl, cancellationToken).ConfigureAwait(false);

        if (status == HttpStatusCode.NotFound)
        {
            return ChannelLookup.NotFound("مفيش قناة عامة بالاسم ده على تلجرام.");
        }

        if (status != HttpStatusCode.OK)
        {
            return ChannelLookup.Unavailable($"تلجرام رد بكود {(int)status}.");
        }

        if (TelegramPreviewParser.LooksLikePreview(html))
        {
            return ChannelLookup.Found(TelegramPreviewParser.ParseIdentity(html, handle));
        }

        if (html.Contains("tgme_page_extra", StringComparison.Ordinal) || html.Contains("tgme_page_title", StringComparison.Ordinal))
        {
            return ChannelLookup.Private("القناة دي خاصة، ومفيش عندنا وصول ليها. استخراج المنتجات بيشتغل على القنوات العامة بس، ومش بنحاول ننضم للقناة ولا بنبعت طلب انضمام. لو القناة بتاعتك، خليها عامة أو ابعتلنا لينك قناة عامة.");
        }

        return ChannelLookup.Unavailable("تلجرام رد بصفحة القارئ ده مش فاهمها.");
    }

    /// <summary>The read without asking how much of the channel it covered.</summary>
    public IAsyncEnumerable<ChannelPost> ReadPostsAsync(
        ChannelHandle handle,
        ChannelPostWindow window,
        CancellationToken cancellationToken) =>
        ReadPostsAsync(handle, window, new SanfBox.Domain.Sources.ChannelReadState(), cancellationToken);

    public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
        ChannelHandle handle,
        ChannelPostWindow window,
        SanfBox.Domain.Sources.ChannelReadState state,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);

        long? before = null;
        var pages = 0;
        var delivered = 0;

        while (pages < _options.MaxPages && delivered < window.MaxPosts)
        {
            var url = before is null
                ? handle.PreviewUrl
                : handle.PreviewUrl + "?before=" + before.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var (status, html) = await GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (status != HttpStatusCode.OK)
            {
                // The posts already handed over stay; the read says it is partial and names the page that failed.
                state.Notice = SanfBox.Domain.Sources.SourceNotice.Partial(
                    SanfBox.Domain.Sources.SourceStopReason.PageFailed,
                    pages,
                    delivered,
                    _options.MaxPages,
                    $"صفحة {pages + 1} مش رجعت من تلجرام");

                throw new ChannelSourceException(ChannelSourceFault.Unavailable, $"Telegram answered {(int)status} while reading page {pages + 1}.");
            }

            var posts = TelegramPreviewParser.ParsePosts(html, handle);
            if (posts.Count == 0)
            {
                // The channel itself ran out: this is all of it.
                state.Notice = SanfBox.Domain.Sources.SourceNotice.Complete(pages, delivered, _options.MaxPages);
                yield break;
            }

            pages++;
            var oldest = posts[0].Id;
            var oldestDate = posts[0].PublishedAt;
            var anyInWindow = false;

            foreach (var post in posts.OrderByDescending(post => post.Id))
            {
                if (post.PublishedAt > window.To)
                {
                    continue;
                }

                if (!window.Contains(post.PublishedAt))
                {
                    continue;
                }

                anyInWindow = true;
                delivered++;
                yield return post;

                if (delivered >= window.MaxPosts)
                {
                    state.Notice = SanfBox.Domain.Sources.SourceNotice.CappedPosts(pages, delivered, _options.MaxPages, window.MaxPosts);
                    yield break;
                }
            }

            if (!anyInWindow && oldestDate < window.From)
            {
                // The channel's posts are older than the window asked for: the range is covered.
                state.Notice = SanfBox.Domain.Sources.SourceNotice.Complete(pages, delivered, _options.MaxPages);
                yield break;
            }

            before = oldest;
            await Task.Delay(_options.PageDelayMilliseconds, cancellationToken).ConfigureAwait(false);
        }

        // The loop ended on its own conditions: the page ceiling was reached with the channel still going.
        state.Notice = SanfBox.Domain.Sources.SourceNotice.Capped(
            SanfBox.Domain.Sources.SourceStopReason.PageCap,
            pages,
            delivered,
            _options.MaxPages);
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, CancellationToken cancellationToken)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var response = await _http.GetAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
                var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return (response.StatusCode, html);
            }
            catch (HttpRequestException error)
            {
                last = error;
                await Task.Delay(500 * (attempt + 1), cancellationToken).ConfigureAwait(false);
            }
        }

        throw new ChannelSourceException(ChannelSourceFault.Unavailable, "Telegram could not be reached.", last!);
    }
}
