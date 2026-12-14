using SanfBox.Domain.Sources;

namespace SanfBox.Application.Ports;

/// <summary>A shop could not be read, with the reason a person can act on.</summary>
public sealed class StoreSourceException : Exception
{
    public StoreSourceException(StorePlatform platform, string message, Exception? inner = null)
        : base(message, inner) => Platform = platform;

    public StoreSourceException(string message, Exception? inner = null)
        : base(message, inner) => Platform = StorePlatform.Custom;

    public StorePlatform Platform { get; }
}
