namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// Whether the host applies pending migrations when it starts. Left null, the host decides from the
/// environment: on in Development so a fresh clone works, off everywhere else, because two instances
/// starting together and migrating at the same time is a real failure and production should be explicit.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public bool? AutoMigrate { get; set; }
}
