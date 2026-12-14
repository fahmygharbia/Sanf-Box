namespace SupplierPack.Domain.Deduplication;

/// <summary>One picture, as the deduplicator sees it: which post it came from and two fingerprints.</summary>
public sealed record ImageIdentity(long PostId, string? ContentHash, PerceptualHash? Hash);
