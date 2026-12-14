using System.Globalization;

namespace SanfBox.Infrastructure.Images;

/// <summary>
/// Finds a number printed in a corner of a product picture. It only finds the number and the words
/// beside it; what the number means is decided by <see cref="StampMeaning"/>, never here.
/// </summary>
public sealed class CornerStampDetector
{
    private readonly ImageReaderOptions _options;

    public CornerStampDetector(ImageReaderOptions options) => _options = options;

    public CornerStamp? Find(IReadOnlyList<OcrToken> tokens, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var minimumHeight = Math.Max(8, height * _options.MinimumTokenHeightRatio);
        var minimumWidth = Math.Max(10, width * _options.MinimumTokenWidthRatio);

        CornerStamp? best = null;
        foreach (var token in tokens)
        {
            if (token.Height < minimumHeight || token.Width < minimumWidth || token.Confidence < _options.MinimumConfidence)
            {
                continue;
            }

            var digits = new string([.. token.Text.Where(char.IsAsciiDigit)]);
            if (digits.Length == 0 || digits.Length != token.Text.Count(char.IsAsciiDigit) && token.Text.Any(char.IsLetter))
            {
                continue;
            }

            if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value is < 2 or > 9999)
            {
                continue;
            }

            if (!IsInCorner(token, width, height))
            {
                continue;
            }

            var stamp = new CornerStamp(value, NeighbourWords(tokens, token), token.Confidence);
            if (best is null || stamp.Confidence > best.Confidence)
            {
                best = stamp;
            }
        }

        return best;
    }

    private bool IsInCorner(OcrToken token, int width, int height)
    {
        var centreX = token.Left + (token.Width / 2.0);
        var centreY = token.Top + (token.Height / 2.0);
        var band = _options.CornerBand;
        var nearHorizontal = centreX < width * band || centreX > width * (1 - band);
        var nearVertical = centreY < height * band || centreY > height * (1 - band);
        return nearHorizontal && nearVertical;
    }

    private static IReadOnlyList<string> NeighbourWords(IReadOnlyList<OcrToken> tokens, OcrToken target)
    {
        var words = new List<string>();
        var right = target.Left + target.Width;
        foreach (var token in tokens)
        {
            if (ReferenceEquals(token, target) || token.Line != target.Line)
            {
                continue;
            }

            var gap = Math.Max(target.Left - (token.Left + token.Width), token.Left - right);
            if (gap <= Math.Max(target.Height, 1) * 2.5)
            {
                words.Add(token.Text);
            }
        }

        return words;
    }
}
