namespace SanfBox.Domain.Sources;

/// <summary>
/// A shop platform this tool can read without a merchant token. Each one is read by its own adapter;
/// nothing else in the tool knows which platform a catalogue came from.
/// </summary>
public enum StorePlatform
{
    Shopify,
    WooCommerce,
    Zid,
    EasyOrders,

    /// <summary>A shop on none of the platforms above: its sitemap and JSON-LD are read instead.</summary>
    Custom,
}

public static class StorePlatformNames
{
    public static string InArabic(this StorePlatform platform) => platform switch
    {
        StorePlatform.Shopify => "شوبيفاي",
        StorePlatform.WooCommerce => "ووكومرس",
        StorePlatform.Zid => "زد",
        StorePlatform.EasyOrders => "ايزي أوردرز",
        _ => "متجر",
    };
}
