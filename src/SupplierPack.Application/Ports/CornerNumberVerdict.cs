namespace SupplierPack.Application.Ports;

/// <summary>What a number printed on a product picture is allowed to mean.</summary>
public enum CornerNumberVerdict
{
    /// <summary>No printed number was found.</summary>
    None,

    /// <summary>The words beside it say pieces, or the post's own text states the same number.</summary>
    UnitsPerCarton,

    /// <summary>Something is printed, but it cannot be told apart from a price with confidence.</summary>
    NeedsReview,
}
