using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// Gemini, the primary reader. One request carries the whole post: every picture inline plus the
/// caption, and the answer is asked for as JSON. A quota refusal is reported as such, which is what
/// tells the fallback to take over.
/// </summary>
public sealed class GeminiVisionReader : IProductVisionReader
{
    private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/";

    private readonly IStoreHttp _http;
    private readonly VisionOptions _options;
    private readonly IProviderCredentialStore? _credentials;

    public GeminiVisionReader(IStoreHttp http, VisionOptions options, IProviderCredentialStore? credentials = null)
    {
        _http = http;
        _options = options;
        _credentials = credentials;
    }

    public string Name => "Gemini " + _options.GeminiModel;

    /// <summary>The provider, not the model: the ceiling is per provider and must not move when the model does.</summary>
    public string Provider => "gemini";

    public async Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        // The key is resolved at the moment of the call: what the admin screen saved comes first, and
        // configuration or the environment is the fallback for a command-line run.
        var key = await KeyAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(key))
        {
            return VisionReading.Failed(Name, "no Gemini key is configured");
        }

        // A retired id must fail here, before anything is sent: a call to one measures a redirect or an error, not a model.
        // Refused only when the id is retired or unknown: a configuration already on a legacy id that Google still serves keeps
        // working, which is the difference between tidying up and breaking somebody's install.
        if (!ModelConfirmation.IsUsable("gemini", _options.GeminiModel))
        {
            return VisionReading.Failed(
                Name,
                $"the model id {_options.GeminiModel} is retired or unknown against Gemini's list (checked {ModelConfirmation.CheckedOn:yyyy-MM-dd}); pick one from the admin screen");
        }

        var url = Endpoint + _options.GeminiModel + ":generateContent?key=" + Uri.EscapeDataString(key);
        var response = await _http.PostAsync(url, null, Body(images, postText), cancellationToken).ConfigureAwait(false);

        if (response is null)
        {
            return VisionReading.Failed(Name, "the model could not be reached");
        }

        if (response.StatusCode == (int)HttpStatusCode.TooManyRequests)
        {
            return VisionReading.Failed(Name, "the free quota is used up", quotaExhausted: true);
        }

        if (!response.IsSuccess)
        {
            return VisionReading.Failed(Name, "the model answered " + response.StatusCode.ToString(CultureInfo.InvariantCulture));
        }

        var answer = Answer(response.Body);
        return VisionJson.TryRead(answer, out var products)
            ? new VisionReading { Products = products, Model = Name }
            : VisionReading.Failed(Name, "the model's answer was not the agreed JSON");
    }

    private async Task<string?> KeyAsync(CancellationToken cancellationToken) =>
        (_credentials is null ? null : await _credentials.SecretAsync("gemini", cancellationToken).ConfigureAwait(false))
        ?? _options.GeminiApiKey;

    public static string Body(IReadOnlyList<VisionImage> images, string? postText)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("contents");
            writer.WriteStartObject();
            writer.WriteStartArray("parts");
            writer.WriteStartObject();
            writer.WriteString("text", VisionPrompt.Instructions + "\n\n" + VisionPrompt.Caption(postText));
            writer.WriteEndObject();

            foreach (var image in images)
            {
                writer.WriteStartObject();
                writer.WriteStartObject("inline_data");
                writer.WriteString("mime_type", image.MimeType);
                writer.WriteString("data", Convert.ToBase64String(image.Bytes));
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteStartObject("generationConfig");
            writer.WriteString("responseMimeType", "application/json");
            writer.WriteNumber("temperature", 0);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string? Answer(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            var text = new StringBuilder();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String)
                {
                    text.Append(value.GetString());
                }
            }

            return text.ToString();
        }
        catch (JsonException)
        {
            return null;
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }
}
