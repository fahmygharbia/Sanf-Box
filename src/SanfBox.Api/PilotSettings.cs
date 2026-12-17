namespace SanfBox.Api;

/// <summary>
/// The two things a buyer reads that nobody here may invent: where the money is sent, and who to contact when something is wrong.
///
/// They are configuration the owner sets, with no default shipped. A page that printed a placeholder - a bank account somebody typed
/// once as an example, a support address that is not monitored - would be worse than a page that refuses, because a buyer would act
/// on it. So an empty value is not a fallback: it is a refusal that names what is missing.
/// </summary>
public sealed record PilotSettings(string? MoneyDestination, string? SupportAddress)
{
    public const string MoneyDestinationKey = "Pilot:MoneyDestination";

    public const string SupportAddressKey = "Pilot:SupportAddress";

    public static PilotSettings FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new PilotSettings(
            configuration[MoneyDestinationKey],
            configuration[SupportAddressKey]);
    }

    /// <summary>The settings that are missing, named in the operator's words so the sentence that refuses can say which one to set.</summary>
    public IReadOnlyList<string> Missing =>
    [
        .. string.IsNullOrWhiteSpace(MoneyDestination) ? ["مكان تحويل الفلوس"] : Array.Empty<string>(),
        .. string.IsNullOrWhiteSpace(SupportAddress) ? ["عنوان الدعم"] : Array.Empty<string>(),
    ];

    /// <summary>Whether a buyer's page may exist at all.</summary>
    public bool IsReady => Missing.Count == 0;
}
