namespace SupplierPack.Domain.Catalogue;

/// <summary>A price the post stated, with the words it was read from so a person can check it.</summary>
public sealed record PriceReading(Money Amount, PriceKind Kind, string Evidence);
