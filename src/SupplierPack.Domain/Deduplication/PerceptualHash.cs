using System.Numerics;

namespace SupplierPack.Domain.Deduplication;

/// <summary>A 64-bit difference hash: two pictures of the same product differ in a few bits.</summary>
public readonly record struct PerceptualHash(ulong Value)
{
    public int DistanceTo(PerceptualHash other) =>
        BitOperations.PopCount(Value ^ other.Value);
}
