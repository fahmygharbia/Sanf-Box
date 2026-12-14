namespace SupplierPack.Application.Building;

public enum PackStage
{
    Resolving,
    ReadingPosts,
    ReadingPictures,
    CollapsingDuplicates,
    Assembling,
}

public sealed record PackProgress(PackStage Stage, int Done, int Total, string Message);
