namespace SupplierPack.Domain.Catalogue;

/// <summary>Where a field's value came from. Never "guessed".</summary>
public enum FieldSource
{
    None,

    /// <summary>The post's own text.</summary>
    Text,

    /// <summary>Text printed on the product picture, read by OCR.</summary>
    Image,

    /// <summary>A vision model looking at the product picture.</summary>
    Vision,
}
