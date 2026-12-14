namespace SanfBox.Infrastructure.Images;

/// <summary>A number printed in a corner of the picture, with the words next to it.</summary>
public sealed record CornerStamp(int Value, IReadOnlyList<string> NeighbourWords, double Confidence);
