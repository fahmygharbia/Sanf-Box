namespace SanfBox.Infrastructure.Images;

public sealed class ImageReaderOptions
{
    public const string SectionName = "Images";

    /// <summary>The tesseract executable. On PATH by default; set a full path when it is not.</summary>
    public string TesseractPath { get; set; } = "tesseract";

    public string Languages { get; set; } = "eng+ara";

    /// <summary>Folder holding the traineddata files, when they are not in tesseract's own folder.</summary>
    public string? TessdataPrefix { get; set; }

    public string PageSegmentationMode { get; set; } = "11";

    public int MinimumConfidence { get; set; } = 45;

    /// <summary>How far into a corner a printed number may sit, as a fraction of the picture.</summary>
    public double CornerBand { get; set; } = 0.32;

    public double MinimumTokenHeightRatio { get; set; } = 0.028;

    public double MinimumTokenWidthRatio { get; set; } = 0.022;

    public int TimeoutSeconds { get; set; } = 60;
}
