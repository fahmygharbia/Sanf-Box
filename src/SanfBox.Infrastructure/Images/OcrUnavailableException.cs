namespace SanfBox.Infrastructure.Images;

public sealed class OcrUnavailableException : Exception
{
    public OcrUnavailableException(string message)
        : base(message)
    {
    }

    public OcrUnavailableException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
