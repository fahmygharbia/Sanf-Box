using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Images;

/// <summary>
/// Reads one product picture: its fingerprints for de-duplication, the words printed on it, and the
/// corner number with its verdict. It never returns a price, because a price only ever comes from text.
/// </summary>
public sealed partial class TesseractProductImageReader : IProductImageReader
{
    private readonly TesseractOcr _ocr;
    private readonly CornerStampDetector _detector;
    private readonly ImageReaderOptions _options;

    public TesseractProductImageReader(TesseractOcr ocr, CornerStampDetector detector, ImageReaderOptions options)
    {
        _ocr = ocr;
        _detector = detector;
        _options = options;
    }

    [GeneratedRegex(@"(?:كود|sku|item|model|موديل)\s*(?:no\.?)?\s*[:#\-]?\s*([A-Za-z]{1,4}[-]?\d{2,6}[A-Za-z0-9-]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SkuKeyword();

    [GeneratedRegex(@"\b([A-Z]{2,4}-\d{3,6})\b", RegexOptions.CultureInvariant)]
    private static partial Regex SkuCode();

    [GeneratedRegex(@"\b(?:ITEM|Pcs)\s*[:#]?\s*([A-Za-z0-9\-]{2,12})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ItemCode();

    public async Task<ProductImageReading> ReadAsync(
        byte[] image,
        string? postText,
        int? textUnitsPerCarton,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        var contentHash = Convert.ToHexStringLower(SHA256.HashData(image));
        var hash = PerceptualHasher.Compute(image);
        var (width, height) = PerceptualHasher.Size(image);

        var path = Path.Combine(Path.GetTempPath(), "sanfbox-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".img");
        await File.WriteAllBytesAsync(path, image, cancellationToken).ConfigureAwait(false);

        try
        {
            var tokens = await _ocr.ReadAsync(path, cancellationToken).ConfigureAwait(false);
            var stamp = _detector.Find(tokens, width, height);

            var verdict = CornerNumberVerdict.None;
            int? units = null;
            if (stamp is not null)
            {
                var (isUnits, sawPrice) = StampMeaning.Read(stamp, textUnitsPerCarton);
                if (isUnits)
                {
                    verdict = CornerNumberVerdict.UnitsPerCarton;
                    units = stamp.Value;
                }
                else
                {
                    verdict = sawPrice || stamp.Value >= 2 ? CornerNumberVerdict.NeedsReview : CornerNumberVerdict.None;
                }
            }

            var text = string.Join(' ', tokens.Select(token => token.Text));
            var candidate = NameFrom(tokens);
            var accepted = ProductNamePlausibility.IsAcceptable(candidate, out var cleaned);
            return new ProductImageReading
            {
                Text = text,
                Name = accepted ? cleaned : null,
                NameRejected = !accepted && !string.IsNullOrWhiteSpace(candidate),
                Sku = SkuFrom(text),
                CornerNumber = stamp?.Value,
                Verdict = verdict,
                UnitsPerCarton = units,
                ContentHash = contentHash,
                PerceptualHash = hash,
                ReaderAvailable = true,
            };
        }
        catch (OcrUnavailableException)
        {
            return new ProductImageReading
            {
                ContentHash = contentHash,
                PerceptualHash = hash,
                ReaderAvailable = false,
                Verdict = CornerNumberVerdict.None,
            };
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // The sweeper in the host clears anything left behind.
            }
        }
    }

    private static string? NameFrom(IReadOnlyList<OcrToken> tokens)
    {
        var best = string.Empty;
        foreach (var group in tokens.GroupBy(token => token.Line))
        {
            var words = group.OrderBy(token => token.Left).Select(token => token.Text).ToList();
            var line = string.Join(' ', words).Trim();
            if (line.Length < 4 || line.Length > 90)
            {
                continue;
            }

            if (!line.Any(char.IsLetter))
            {
                continue;
            }

            var digits = line.Count(char.IsAsciiDigit);
            if (digits > line.Length / 2)
            {
                continue;
            }

            if (line.Length > best.Length)
            {
                best = line;
            }
        }

        return best.Length == 0 ? null : best;
    }

    private static string? SkuFrom(string text)
    {
        foreach (var regex in new[] { SkuKeyword(), SkuCode(), ItemCode() })
        {
            var match = regex.Match(text);
            if (match.Success)
            {
                return match.Groups[1].Value.ToUpperInvariant();
            }
        }

        return null;
    }
}
