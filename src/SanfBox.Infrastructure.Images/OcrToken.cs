namespace SanfBox.Infrastructure.Images;

/// <summary>One word tesseract read, with the box it occupied.</summary>
public sealed record OcrToken(string Text, double Confidence, int Left, int Top, int Width, int Height, int Line);
