namespace SanfBox.Domain.Sources;

/// <summary>
/// What the shop answered when asked, one flag per platform, before anything is read in bulk. Each
/// flag is set only by the platform's own public endpoint answering in its own shape.
/// </summary>
public sealed record StoreProbes
{
    public bool ShopifyProducts { get; init; }

    public bool WooStoreApi { get; init; }

    public bool ZidProducts { get; init; }

    public bool EasyOrdersApi { get; init; }

    public bool NothingAnswered => !ShopifyProducts && !WooStoreApi && !ZidProducts && !EasyOrdersApi;
}

/// <summary>
/// Which adapter handles a shop, decided only from what the shop answered. The order is deliberate:
/// the more specific platform endpoint wins, and a shop that answered none of them is read the slow
/// way, from its sitemap.
/// </summary>
public static class PlatformSignature
{
    public static StorePlatform Detect(StoreProbes probes)
    {
        ArgumentNullException.ThrowIfNull(probes);

        if (probes.EasyOrdersApi)
        {
            return StorePlatform.EasyOrders;
        }

        if (probes.ZidProducts)
        {
            return StorePlatform.Zid;
        }

        if (probes.WooStoreApi)
        {
            return StorePlatform.WooCommerce;
        }

        if (probes.ShopifyProducts)
        {
            return StorePlatform.Shopify;
        }

        return StorePlatform.Custom;
    }
}
