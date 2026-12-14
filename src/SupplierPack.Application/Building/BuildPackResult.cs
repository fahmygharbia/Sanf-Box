using SupplierPack.Domain.Catalogue;

namespace SupplierPack.Application.Building;

public sealed record BuildPackResult(
    SupplierPackDocument Document,
    IReadOnlyDictionary<string, byte[]> Pictures);
