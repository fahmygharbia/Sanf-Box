namespace SanfBox.Domain.Catalogue;

/// <summary>
/// Which path built the pack. It is recorded rather than inferred, because the two paths produce
/// different rows and a person reading the pack is owed the difference.
/// </summary>
public enum PackMode
{
    /// <summary>Text plus local OCR: no model, no quota, names only what the picture prints.</summary>
    Ocr,

    /// <summary>The chosen model read each group of pictures together with its caption.</summary>
    Vision,
}
