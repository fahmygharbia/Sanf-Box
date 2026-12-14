using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using SupplierPack.Domain.Channels;
using SupplierPack.Domain.Posts;

namespace SupplierPack.Sources.Telegram;

/// <summary>
/// Reads the public preview page (t.me/s/handle) into a supplier and its posts. Pure: it takes the
/// HTML and returns records, so every rule here is testable against a saved page.
/// </summary>
public static partial class TelegramPreviewParser
{
    [GeneratedRegex(@"background-image:url\('([^']+)'\)", RegexOptions.CultureInvariant)]
    private static partial Regex PhotoUrl();

    [GeneratedRegex("<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"(?<num>[\d,.]+)\s*(?<unit>K|M)?\s*subscribers", RegexOptions.CultureInvariant)]
    private static partial Regex SubscriberCount();

    public static bool LooksLikePreview(string html) =>
        html.Contains("tgme_channel_info", StringComparison.Ordinal);

    public static SupplierIdentity ParseIdentity(string html, ChannelHandle handle)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var title = document.QuerySelector(".tgme_channel_info_header_title")?.TextContent.Trim() ?? string.Empty;
        var aboutElement = document.QuerySelector(".tgme_channel_info_description");
        var about = aboutElement is null ? string.Empty : Clean(aboutElement.InnerHtml);
        var photo = document.QuerySelector(".tgme_channel_info_header i img")?.GetAttribute("src");

        var counters = document.QuerySelectorAll(".tgme_channel_info_counter");
        int? subscribers = null;
        foreach (var counter in counters)
        {
            var text = counter.TextContent;
            if (text.Contains("subscriber", StringComparison.OrdinalIgnoreCase))
            {
                subscribers = ParseCount(text);
            }
        }

        var contacts = ContactExtractor.FromAbout(about);
        return new SupplierIdentity(handle, title, about, contacts, photo, subscribers);
    }

    public static IReadOnlyList<ChannelPost> ParsePosts(string html, ChannelHandle handle)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlParser().ParseDocument(html);
        var posts = new List<ChannelPost>();

        foreach (var message in document.QuerySelectorAll(".tgme_widget_message"))
        {
            var dataPost = message.GetAttribute("data-post");
            if (string.IsNullOrEmpty(dataPost))
            {
                continue;
            }

            var slash = dataPost.LastIndexOf('/');
            if (slash < 0 || !long.TryParse(dataPost[(slash + 1)..], CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }

            var time = message.QuerySelector("time")?.GetAttribute("datetime");
            if (time is null || !DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published))
            {
                continue;
            }

            var textElement = message.QuerySelector(".tgme_widget_message_text");
            var text = textElement is null ? null : Clean(textElement.InnerHtml);

            var media = new List<PostMedia>();
            var index = 0;
            foreach (var photo in message.QuerySelectorAll("a.tgme_widget_message_photo_wrap"))
            {
                var style = photo.GetAttribute("style") ?? string.Empty;
                var match = PhotoUrl().Match(style);
                if (match.Success)
                {
                    media.Add(new PostMedia(MediaKind.Photo, match.Groups[1].Value, index++));
                }
            }

            foreach (var video in message.QuerySelectorAll("video"))
            {
                var source = video.GetAttribute("src");
                if (!string.IsNullOrEmpty(source))
                {
                    media.Add(new PostMedia(MediaKind.Video, source, index++));
                }
            }

            posts.Add(new ChannelPost(handle, id, published, text, media));
        }

        posts.Sort((left, right) => left.Id.CompareTo(right.Id));
        return posts;
    }

    public static long? OldestPostId(string html)
    {
        var posts = ParsePosts(html, default);
        return posts.Count == 0 ? null : posts[0].Id;
    }

    private static string Clean(string html)
    {
        var withBreaks = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        var withoutTags = Tag().Replace(withBreaks, string.Empty);
        return WebUtility.HtmlDecode(withoutTags).Replace("\u200B", string.Empty, StringComparison.Ordinal).Trim();
    }

    private static int? ParseCount(string text)
    {
        var match = SubscriberCount().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups["num"].Value.Replace(",", string.Empty, StringComparison.Ordinal);
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        if (match.Groups["unit"].Value == "K")
        {
            value *= 1000;
        }
        else if (match.Groups["unit"].Value == "M")
        {
            value *= 1_000_000;
        }

        return (int)Math.Round(value);
    }
}
