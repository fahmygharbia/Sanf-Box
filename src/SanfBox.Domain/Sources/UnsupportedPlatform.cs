namespace SanfBox.Domain.Sources;

/// <summary>
/// The platforms the plan names that this milestone does not read. A Facebook page or group is one of them: reading
/// it means walking a login-walled, rate-limited surface on somebody else's account, and the plan allows the answer
/// to be an honest no. The refusal happens before a single request leaves, and it says what does work, because a
/// blank failure leaves the person with nothing to try next.
/// </summary>
public static class UnsupportedPlatform
{
    /// <summary>Hosts under these are declined. Matched on a label boundary, never on a substring.</summary>
    private static readonly string[] Facebook =
    [
        "facebook.com",
        "fb.com",
        "fb.me",
        "facebook.net",
        "fb.watch",
    ];

    /// <summary>The platform's name when this address is one we decline to read, otherwise null.</summary>
    public static string? For(StoreAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var host = address.Host;
        foreach (var domain in Facebook)
        {
            // "facebook.com" and "m.facebook.com" are the platform; "notfacebook.com" and "facebook.com.example"
            // are somebody else's site, and refusing those would turn a real shop away.
            if (host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
            {
                return "فيسبوك";
            }
        }

        return null;
    }

    /// <summary>
    /// The same answer for a link pasted into the channel field. A Facebook link there is not a channel name and
    /// would be refused as a bad handle, which says less than the platform's own sentence does.
    /// </summary>
    public static string? ForInput(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var text = input.Trim();
        if (!text.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        return StoreAddress.TryCreate(text, out var address, out _) ? For(address) : null;
    }

    /// <summary>The sentence a person reads instead of a failure, naming what to do instead.</summary>
    public static string Sentence(string platform) =>
        platform + " مش من المصادر اللي بنقراها: الصفحات والجروبات هناك محتاجة تسجيل دخول وحدود قراءة. "
        + "نزّل ملف الأسعار من الصفحة واستورده من «استيراد ملف»، أو الصق لينك المتجر نفسه.";
}
