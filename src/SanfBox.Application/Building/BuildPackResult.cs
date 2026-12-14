using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

public sealed record BuildPackResult(
    SanfBoxDocument Document,
    IReadOnlyDictionary<string, byte[]> Pictures);
