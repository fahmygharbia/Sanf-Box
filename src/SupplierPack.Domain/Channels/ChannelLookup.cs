namespace SupplierPack.Domain.Channels;

public enum ChannelLookupStatus
{
    Found,

    /// <summary>Telegram answered and there is no such channel.</summary>
    NotFound,

    /// <summary>The channel exists but its preview is closed to the public, so there is nothing to read.</summary>
    Private,

    /// <summary>Telegram could not be read right now. Retrying later is the only useful move.</summary>
    Unavailable,
}

public sealed record ChannelLookup(ChannelLookupStatus Status, SupplierIdentity? Identity, string Detail)
{
    public static ChannelLookup Found(SupplierIdentity identity) =>
        new(ChannelLookupStatus.Found, identity, string.Empty);

    public static ChannelLookup NotFound(string detail) => new(ChannelLookupStatus.NotFound, null, detail);

    public static ChannelLookup Private(string detail) => new(ChannelLookupStatus.Private, null, detail);

    public static ChannelLookup Unavailable(string detail) => new(ChannelLookupStatus.Unavailable, null, detail);
}
