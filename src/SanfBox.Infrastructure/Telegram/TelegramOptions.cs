namespace SanfBox.Infrastructure.Telegram;

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string BaseUrl { get; set; } = "https://t.me";

    /// <summary>Polite pause between preview pages, in milliseconds.</summary>
    public int PageDelayMilliseconds { get; set; } = 700;

    /// <summary>A hard ceiling on pages walked for one channel, so a run cannot walk forever.</summary>
    public int MaxPages { get; set; } = 1000;

    public int RequestTimeoutSeconds { get; set; } = 30;

    public string UserAgent { get; set; } =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36";
}
