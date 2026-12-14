namespace SupplierPack.Sources.Abstractions;

/// <summary>Why a channel could not be read. The UI says the plain sentence for each.</summary>
public enum ChannelSourceFault
{
    NotFound,
    Private,
    Unavailable,
    Throttled,
    Malformed,
}
