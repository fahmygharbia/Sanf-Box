using SupplierPack.Domain.Channels;

namespace SupplierPack.Application.Building;

/// <summary>A channel that cannot become a pack, with the sentence the screen shows.</summary>
public sealed class PackBuildException : Exception
{
    public PackBuildException(ChannelLookupStatus status, string message)
        : base(message) => Status = status;

    public ChannelLookupStatus Status { get; }
}
