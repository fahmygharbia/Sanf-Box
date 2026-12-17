namespace SanfBox.Domain.Catalogue;

/// <summary>
/// What makes one product one product: its supplier and its name, and never the name alone.
///
/// Two suppliers can both write "شامبو جوز الهند" and they are two products, each belonging to its own supplier - the only
/// difference that matters is the supplier, so a name that matches across suppliers must never merge them. And a product always
/// has a name: a write that carries none is refused here rather than stored nameless and lost from every filter that searches by
/// name, which is exactly what happened while the manual route and the import could write an offer on its own.
/// </summary>
public static class ProductIdentity
{
    /// <summary>The identity of a product, or an exception when there is no name to build one from.</summary>
    public static string For(string supplierId, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("a product always has a name: a write with no name is refused, not stored nameless", nameof(title));
        }

        // One shape for one name: trimmed, inner runs of whitespace collapsed, and lower-cased so the same name typed twice is one
        // product. The supplier stays in the key, which is what keeps two suppliers' catalogues apart.
        var name = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        return "product:" + supplierId.Trim().ToLowerInvariant() + "|" + name;
    }
}
