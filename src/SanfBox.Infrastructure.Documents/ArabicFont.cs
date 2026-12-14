using QuestPDF.Drawing;

namespace SanfBox.Infrastructure.Documents;

/// <summary>Registers the Arabic font the PDF embeds, so the pack looks the same on a phone with no Arabic fonts.</summary>
public static class ArabicFont
{
    public const string Family = "Noto Sans Arabic";

    private static readonly object Gate = new();
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            foreach (var name in new[] { "NotoSansArabic-Regular.ttf", "NotoSansArabic-Bold.ttf" })
            {
                using var stream = typeof(ArabicFont).Assembly.GetManifestResourceStream("SanfBox.Infrastructure.Documents.Fonts." + name);
                if (stream is not null)
                {
                    FontManager.RegisterFontFromStream(stream);
                }
            }

            _registered = true;
        }
    }
}
