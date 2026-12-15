namespace SanfBox.Domain.Catalogue;

/// <summary>The numbers the cover page states, so the pack says what it was built from.</summary>
public sealed record PackStats
{
    public int PostsRead { get; init; }

    public int PostsWithText { get; init; }

    public int PostsWithoutText { get; init; }

    public int Products { get; init; }

    public int DuplicatesCollapsed { get; init; }

    public int LargestDuplicateGroup { get; init; }

    public int PicturesRead { get; init; }

    public int PictureReadFailures { get; init; }

    public int ProductsWithoutPrice { get; init; }

    public int ProductsWithoutUnitsPerCarton { get; init; }

    /// <summary>Posts that read as a greeting or a bare offer, so they were not turned into a row.</summary>
    public int PostsSkipped { get; init; }
}
