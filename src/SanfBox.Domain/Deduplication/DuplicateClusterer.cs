namespace SanfBox.Domain.Deduplication;

/// <summary>
/// Collapses posts that show the same picture. Two posts are the same product when any picture in
/// one is byte-identical to a picture in the other, or close enough by perceptual hash.
/// </summary>
public static class DuplicateClusterer
{
    public const int DefaultMaxDistance = 8;

    private const int Bands = 4;
    private const int BandBits = 16;
    private const ulong BandMask = 0xFFFF;

    /// <summary>Groups of post ids, each group one product. Order follows the first post seen.</summary>
    public static IReadOnlyList<IReadOnlyList<long>> Cluster(
        IReadOnlyList<ImageIdentity> images,
        int maxDistance = DefaultMaxDistance)
    {
        ArgumentNullException.ThrowIfNull(images);

        var postIds = images.Select(image => image.PostId).Distinct().ToList();
        var parent = new Dictionary<long, long>();
        foreach (var postId in postIds)
        {
            parent[postId] = postId;
        }

        long Find(long id)
        {
            while (parent[id] != id)
            {
                parent[id] = parent[parent[id]];
                id = parent[id];
            }

            return id;
        }

        void Union(long left, long right)
        {
            var leftRoot = Find(left);
            var rightRoot = Find(right);
            if (leftRoot != rightRoot)
            {
                parent[rightRoot] = leftRoot;
            }
        }

        // Byte-identical pictures: an exact dictionary hit, no comparisons needed. The key carries the supplier, so a
        // photo shared by two suppliers is two offers and never one product.
        var byContent = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var image in images)
        {
            if (string.IsNullOrEmpty(image.ContentHash))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(image.Supplier))
            {
                // No supplier means no identity to compare against: the picture cannot join anything.
                continue;
            }

            var key = image.Supplier.ToUpperInvariant() + "|" + image.ContentHash;
            if (byContent.TryGetValue(key, out var earlier))
            {
                Union(earlier, image.PostId);
            }
            else
            {
                byContent[key] = image.PostId;
            }
        }

        // Near-identical pictures: banded hashing narrows the candidates, the Hamming distance decides.
        var buckets = new Dictionary<(int Band, ushort Value), List<ImageIdentity>>();
        foreach (var image in images)
        {
            if (image.Hash is not { } hash)
            {
                continue;
            }

            for (var band = 0; band < Bands; band++)
            {
                var slice = (ushort)((hash.Value >> (band * BandBits)) & BandMask);
                var key = (band, slice);
                if (!buckets.TryGetValue(key, out var bucket))
                {
                    bucket = [];
                    buckets[key] = bucket;
                }

                bucket.Add(image);
            }
        }

        var compared = new HashSet<(long, long)>();
        foreach (var bucket in buckets.Values)
        {
            for (var i = 0; i < bucket.Count; i++)
            {
                for (var j = i + 1; j < bucket.Count; j++)
                {
                    var left = bucket[i];
                    var right = bucket[j];
                    if (left.PostId == right.PostId || left.Hash is not { } leftHash || right.Hash is not { } rightHash)
                    {
                        continue;
                    }

                    var pair = left.PostId < right.PostId ? (left.PostId, right.PostId) : (right.PostId, left.PostId);
                    if (!compared.Add(pair))
                    {
                        continue;
                    }

                    // Close enough to be the same picture, but two suppliers offering the same photo are two offers:
                    // a merge across them would put one seller's price under another seller's product.
                    if (left.SameOfferAs(right) && leftHash.DistanceTo(rightHash) <= maxDistance)
                    {
                        Union(left.PostId, right.PostId);
                    }
                }
            }
        }

        var groups = new Dictionary<long, List<long>>();
        var order = new List<long>();
        foreach (var postId in postIds)
        {
            var rootId = Find(postId);
            if (!groups.TryGetValue(rootId, out var members))
            {
                members = [];
                groups[rootId] = members;
                order.Add(rootId);
            }

            members.Add(postId);
        }

        return [.. order.Select(rootId => (IReadOnlyList<long>)groups[rootId])];
    }
}
