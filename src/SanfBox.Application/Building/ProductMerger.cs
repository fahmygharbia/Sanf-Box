using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Extraction;

namespace SanfBox.Application.Building;

/// <summary>
/// Folds every copy of one product into a single row. The row keeps the most complete copy as its
/// representative, then takes each missing field from the other copies, preferring text over a
/// picture for every field it can.
/// </summary>
public static class ProductMerger
{
    public static ProductEntry Merge(IReadOnlyList<ProductCandidate> members, int position)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (members.Count == 0)
        {
            throw new ArgumentException("A product needs at least one post.", nameof(members));
        }

        var ordered = members
            .OrderByDescending(member => member.Completeness)
            .ThenBy(member => member.PublishedAt)
            .ToList();
        var representative = ordered[0];

        var name = Pick(ordered, member => member.Name, member => member.NameSource);
        var sku = Pick(ordered, member => member.Sku, member => member.SkuSource);
        var split = ProductCodeSplitter.Split(name.Value, sku.Value);
        name = (split.Name, name.Source);
        sku = (split.Sku, sku.Source);
        var units = Pick(ordered, member => member.UnitsPerCarton, member => member.UnitsPerCartonSource);

        var unitPrice = ordered.Select(member => member.UnitPrice).FirstOrDefault(price => price is not null);
        var cartonPrice = ordered.Select(member => member.CartonPrice).FirstOrDefault(price => price is not null);
        var quantity = ordered.Select(member => member.Quantity).FirstOrDefault(value => value is not null);

        return new ProductEntry
        {
            Position = position,
            Post = representative.Post,
            Name = name.Value,
            NameSource = name.Source,
            Sku = sku.Value,
            UnitsPerCarton = units.Value,
            UnitsPerCartonSource = units.Source,
            UnitPrice = unitPrice,
            CartonPrice = cartonPrice,
            Quantity = quantity,
            ImageUrl = representative.ImageUrl,
            Status = StatusOf(representative, name.Source, members),
            NameRejection = name.Value is null
                ? ordered.Select(member => member.TextNameRejection).FirstOrDefault(rejection => rejection is not null)
                : null,
            RepostCount = members.Count,
            SourcePostIds = [.. members.Select(member => member.PostId).OrderBy(id => id)],
        };
    }

    private static DataStatus StatusOf(
        ProductCandidate representative,
        FieldSource nameSource,
        IReadOnlyList<ProductCandidate> members) => nameSource switch
        {
            FieldSource.Image or FieldSource.Vision => DataStatus.ImageRead,
            FieldSource.Text => DataStatus.Text,
            _ => members.Any(member => member.PictureNameRejected || member.TextNameRejection is not null)
                ? DataStatus.NeedsReview
                : representative.Post.HasText ? DataStatus.Text : DataStatus.ImageOnly,
        };

    private static (T? Value, FieldSource Source) Pick<T>(
        IReadOnlyList<ProductCandidate> members,
        Func<ProductCandidate, T?> value,
        Func<ProductCandidate, FieldSource> source)
        where T : class
    {
        foreach (var member in members)
        {
            var candidate = value(member);
            if (candidate is not null)
            {
                return (candidate, source(member));
            }
        }

        return (null, FieldSource.None);
    }

    private static (int? Value, FieldSource Source) Pick(
        IReadOnlyList<ProductCandidate> members,
        Func<ProductCandidate, int?> value,
        Func<ProductCandidate, FieldSource> source)
    {
        foreach (var member in members)
        {
            var candidate = value(member);
            if (candidate is not null)
            {
                return (candidate, source(member));
            }
        }

        return (null, FieldSource.None);
    }
}
