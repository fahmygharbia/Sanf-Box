namespace SanfBox.Domain.Sources;

/// <summary>How much of a source was actually read.</summary>
public enum SourceCompleteness
{
    /// <summary>The source ran out on its own: this is all of it.</summary>
    Complete,

    /// <summary>A limit stopped the read, so there is more that was not read.</summary>
    Capped,

    /// <summary>Something failed part of the way, so what came back is some of it.</summary>
    Partial,
}

/// <summary>What ended the read. Named so a pack can say why it stopped rather than only that it did.</summary>
public enum SourceStopReason
{
    /// <summary>The source had nothing more to give.</summary>
    RanOut,

    /// <summary>The page ceiling was reached.</summary>
    PageCap,

    /// <summary>The product ceiling was reached.</summary>
    ProductCap,

    /// <summary>The post ceiling was reached, which is what bounds a channel read.</summary>
    PostCap,

    /// <summary>A later page failed. What came before it is kept, and the failure is not hidden.</summary>
    PageFailed,
}

/// <summary>
/// What a read of a source actually covered. The rule this type exists for: nothing may claim to be the whole of a
/// source unless the source ran out by itself. A capped or partial read says so, in the pack as well as here, because a
/// supplier's list presented as complete when half of it was read is a wrong answer dressed as a good one.
/// </summary>
public sealed record SourceNotice(
    SourceCompleteness Completeness,
    SourceStopReason StoppedBecause,
    int PagesRead,
    int ProductsRead,
    int PageCap,
    int? ProductCap = null,
    string? Detail = null,
    int? SitemapsRead = null,
    bool SitemapCapReached = false)
{
    /// <summary>True only when the source itself ran out. Nothing else may be presented as the full catalogue.</summary>
    public bool ClaimsFullHistory => Completeness == SourceCompleteness.Complete && StoppedBecause == SourceStopReason.RanOut;

    public static SourceNotice Complete(int pages, int products, int pageCap) =>
        new(SourceCompleteness.Complete, SourceStopReason.RanOut, pages, products, pageCap);

    public static SourceNotice Capped(SourceStopReason reason, int pages, int products, int pageCap, int? productCap = null) =>
        new(SourceCompleteness.Capped, reason, pages, products, pageCap, productCap);

    public static SourceNotice Partial(SourceStopReason reason, int pages, int products, int pageCap, string? detail = null) =>
        new(SourceCompleteness.Partial, reason, pages, products, pageCap, null, detail);

    public static SourceNotice CappedPosts(int pages, int posts, int pageCap, int postCap) =>
        new(SourceCompleteness.Capped, SourceStopReason.PostCap, pages, posts, pageCap, postCap);

    /// <summary>
    /// The notice for a read that has finished, from what its loop saw: a page that failed after the first makes it
    /// partial whatever else happened, a loop that ran out is complete, and anything else stopped at a ceiling. Every
    /// adapter uses this so they all answer the same way to the same events.
    /// </summary>
    public static SourceNotice For(int pages, int products, int pageCap, int? productCap, bool ranOut, bool pageFailed, string? detail = null)
    {
        if (pageFailed)
        {
            return Partial(SourceStopReason.PageFailed, pages, products, pageCap, detail);
        }

        if (ranOut)
        {
            return Complete(pages, products, pageCap);
        }

        if (productCap is { } cap && products >= cap)
        {
            return Capped(SourceStopReason.ProductCap, pages, products, pageCap, cap);
        }

        return Capped(SourceStopReason.PageCap, pages, products, pageCap);
    }

    /// <summary>The line a pack prints under the supplier's name, or nothing at all when the read was whole.</summary>
    public string? Sentence => Completeness switch
    {
        SourceCompleteness.Complete => null,
        SourceCompleteness.Capped when StoppedBecause == SourceStopReason.PageCap =>
            $"اتقرأ {ProductsRead} منتج من {PagesRead} صفحة، ووقفنا عند حد الصفحات ({PageCap}). فيه باقي متقراش.",
        SourceCompleteness.Capped when StoppedBecause == SourceStopReason.PostCap =>
            $"اتقرأ {ProductsRead} بوست، ووقفنا عند حد البوستات ({ProductCap}). فيه باقي متقراش.",
        SourceCompleteness.Capped when StoppedBecause == SourceStopReason.ProductCap =>
            $"اتقرأ {ProductsRead} منتج، ووقفنا عند حد المنتجات ({ProductCap}). فيه باقي متقراش.",
        SourceCompleteness.Capped =>
            $"اتقرأ {ProductsRead} منتج من {PagesRead} صفحة، والقراءة وقفت عند حد.",
        SourceCompleteness.Partial =>
            $"اتقرأ {ProductsRead} منتج من {PagesRead} صفحة، وصفحة بعدها مش رجعت. اللي اتقرا متسجل، والباقي مش هنا.",
        _ => null,
    };
}
