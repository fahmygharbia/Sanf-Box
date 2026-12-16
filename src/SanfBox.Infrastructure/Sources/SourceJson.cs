using System.Text.Json;

namespace SanfBox.Infrastructure.Sources;

/// <summary>
/// Parsing a shop's answer without letting a broken body escape as an exception. A 200 that is not JSON is a page that
/// did not answer properly, and every adapter routes that through its failed-page path rather than aborting a read that
/// already has products in hand.
/// </summary>
internal static class SourceJson
{
    public static JsonDocument? TryParse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
