using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// What the bundled fonts can actually draw. A supplier's post can carry emoji, flags, zero-width joiners
/// and other characters that neither Noto Sans Arabic nor Lato has a glyph for, and a single one of them
/// used to abort a finished build at the last step. The characters are dropped before the text reaches a
/// writer, so the page keeps every word it can draw and loses only the picture-characters it cannot.
/// </summary>
public static class FontSafe
{
    /// <summary>The same document with text the fonts cannot draw removed. Numbers and Arabic are untouched.</summary>
    public static SanfBoxDocument Document(SanfBoxDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document with
        {
            Supplier = document.Supplier with
            {
                Title = Text(document.Supplier.Title),
                About = Text(document.Supplier.About),
                AgentDirectedNote = document.Supplier.AgentDirectedNote is { } note ? Text(note) : null,
            },
            Products = [.. document.Products.Select(product => product with
            {
                Name = product.Name is { } name ? Text(name) : null,
                Sku = product.Sku is { } sku ? Text(sku) : null,
            })],
        };
    }

    /// <summary>One string with every character the fonts have no glyph for removed.</summary>
    public static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var kept = new System.Text.StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (Drawable(rune))
            {
                kept.Append(rune.ToString());
            }
        }

        return kept.ToString().Trim();
    }

    /// <summary>Emoji, flags, pictographs, variation selectors and the invisible joiners are not drawable.</summary>
    private static bool Drawable(System.Text.Rune rune)
    {
        var code = rune.Value;

        return rune.IsAscii
            ? code >= 0x20 || code == '\t'
            : code switch
            {
                >= 0x1F000 and <= 0x1FAFF => false, // emoji, flags, pictographs
                >= 0x2600 and <= 0x27BF => false,   // misc symbols and dingbats
                >= 0x2B00 and <= 0x2BFF => false,   // arrows and shapes
                >= 0xFE00 and <= 0xFE0F => false,   // variation selectors
                0x200B or 0x200C or 0x200D or 0x200E or 0x200F or 0xFEFF => false, // zero width and marks
                >= 0xD800 and <= 0xDFFF => false,   // lone surrogates
                _ => true,
            };
    }
}
