using System.Globalization;
using System.Text;

namespace SanfBox.Api;

/// <summary>Escapes control characters so untrusted log values cannot create extra log records.</summary>
internal static class LogValue
{
    public static string? Escape(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var escapedLineEndings = value
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        var escaped = new StringBuilder(escapedLineEndings.Length);
        foreach (var character in escapedLineEndings)
        {
            if (character == '\t')
            {
                escaped.Append("\\t");
            }
            else if (char.IsControl(character) || character is '\u2028' or '\u2029')
            {
                escaped.Append("\\u");
                escaped.Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }
}
