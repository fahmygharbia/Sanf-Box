using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// Cloudflare Workers AI, the fallback for when the primary's free quota is gone. Same contract, same
/// single request per post, pictures as data URLs.
/// </summary>
public sealed class CloudflareVisionReader : IProductVisionReader
{
    private const string Endpoint = "https://api.cloudflare.com/client/v4/accounts/";

    private readonly IStoreHttp _http;
    private readonly VisionOptions _options;
    private readonly IProviderCredentialStore? _credentials;

    public CloudflareVisionReader(IStoreHttp http, VisionOptions options, IProviderCredentialStore? credentials = null)
    {
        _http = http;
        _options = options;
        _credentials = credentials;
    }

    public string Name => "Cloudflare " + _options.CloudflareModel;

    /// <summary>The provider, not the model: the ceiling is per provider and must not move when the model does.</summary>
    public string Provider => "cloudflare";

    public async Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        // Same rule as the primary: the saved credential wins, configuration is the fallback.
        var token = (_credentials is null ? null : await _credentials.SecretAsync("cloudflare", cancellationToken).ConfigureAwait(false))
            ?? _options.CloudflareApiToken;

        if (string.IsNullOrWhiteSpace(_options.CloudflareAccountId) || string.IsNullOrWhiteSpace(token))
        {
            return VisionReading.Failed(Name, "no Cloudflare account or token is configured");
        }

        var url = Endpoint + _options.CloudflareAccountId + "/ai/run/" + _options.CloudflareModel;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Authorization"] = "Bearer " + token,
        };

        var response = await _http.PostAsync(url, headers, Body(images, postText), cancellationToken).ConfigureAwait(false);

        if (response is null)
        {
            return VisionReading.Failed(Name, "the model could not be reached");
        }

        if (response.StatusCode == (int)HttpStatusCode.TooManyRequests)
        {
            return VisionReading.Failed(Name, "the free allowance is used up", quotaExhausted: true);
        }

        if (!response.IsSuccess)
        {
            return VisionReading.Failed(Name, "the model answered " + response.StatusCode.ToString(CultureInfo.InvariantCulture));
        }

        return VisionJson.TryRead(Answer(response.Body), out var products)
            ? new VisionReading { Products = products, Model = Name }
            : VisionReading.Failed(Name, "the model's answer was not the agreed JSON");
    }

    public static string Body(IReadOnlyList<VisionImage> images, string? postText)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("messages");
            writer.WriteStartObject();
            writer.WriteString("role", "user");
            writer.WriteStartArray("content");
            writer.WriteStartObject();
            writer.WriteString("type", "text");
            writer.WriteString("text", VisionPrompt.Instructions + "\n\n" + VisionPrompt.Caption(postText));
            writer.WriteEndObject();

            foreach (var image in images)
            {
                writer.WriteStartObject();
                writer.WriteString("type", "image_url");
                writer.WriteStartObject("image_url");
                writer.WriteString("url", "data:" + image.MimeType + ";base64," + Convert.ToBase64String(image.Bytes));
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string? Answer(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("result", out var result))
            {
                return null;
            }

            return result.TryGetProperty("response", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()
                : result.ValueKind == JsonValueKind.String ? result.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
