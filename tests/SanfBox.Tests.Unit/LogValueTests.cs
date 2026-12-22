using SanfBox.Api;

namespace SanfBox.Tests.Unit;

public sealed class LogValueTests
{
    [Fact]
    public void Escapes_line_endings_and_other_control_characters_without_dropping_them()
    {
        const string value = "first\r\nsecond\t\u0001\u007f\u0085\u2028\u2029";

        var escaped = LogValue.Escape(value);

        Assert.Equal("first\\r\\nsecond\\t\\u0001\\u007F\\u0085\\u2028\\u2029", escaped);
    }

    [Fact]
    public void Preserves_plain_text_and_null_values()
    {
        Assert.Equal("a normal log value", LogValue.Escape("a normal log value"));
        Assert.Equal(string.Empty, LogValue.Escape(string.Empty));
        Assert.Null(LogValue.Escape(null));
    }
}
