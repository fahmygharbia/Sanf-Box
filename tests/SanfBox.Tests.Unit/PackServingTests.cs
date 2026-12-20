using SanfBox.Application.Suppliers;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Unit;

/// <summary>
/// Serving a stored pack is serving the source it was built from. These cases state the refusals: a source that is denied,
/// paused, expired or revoked stops the download, a source that is fine does not, and a pack whose source the directory has
/// never heard of is not refused by this rule - it is scoped to its owner, which is a different guarantee and is not this
/// one's to claim.
/// </summary>
public sealed class PackServingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static DirectoryEntry Entry(SourceStatus status, DateTimeOffset? expiresAt = null) =>
        new(
            "sup-1",
            "توريد الجملة",
            SupplierVisibility.Visible,
            [new SupplierSource(SourceKind.TelegramChannel, "shop", status, null, null, expiresAt)],
            [],
            null,
            null);

    [Fact]
    public void AQualifiedSourceIsServed()
    {
        Assert.Null(PackServing.Refusal(Entry(SourceStatus.Qualified), "acc-1", Now));
    }

    [Theory]
    [InlineData(SourceStatus.Denied)]
    [InlineData(SourceStatus.Paused)]
    [InlineData(SourceStatus.Revoked)]
    public void AWithdrawnSourceIsNotServed(SourceStatus status)
    {
        var refusal = PackServing.Refusal(Entry(status), "acc-1", Now);

        Assert.NotNull(refusal);
        Assert.Contains("الدليل", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void ASourceWhoseEndDateHasPassedIsNotServed()
    {
        var entry = Entry(SourceStatus.Qualified, Now.AddDays(-1));

        Assert.NotNull(PackServing.Refusal(entry, "acc-1", Now));
        Assert.Null(PackServing.Refusal(Entry(SourceStatus.Qualified, Now.AddDays(1)), "acc-1", Now));
    }

    [Fact]
    public void AHiddenSupplierIsNotServed()
    {
        var hidden = Entry(SourceStatus.Qualified) with { Visibility = SupplierVisibility.Hidden };

        Assert.NotNull(PackServing.Refusal(hidden, "acc-1", Now));
    }

    [Fact]
    public void ASourceTheDirectoryHasNeverHeardOfIsNotRefusedByThisRule()
    {
        // A build from before the directory existed has no entry to consult. That pack stays owner-scoped by the download's
        // own check; this rule says so by staying out of the way rather than implying the other guarantee.
        Assert.Null(PackServing.Refusal(null, "acc-1", Now));
    }

    [Fact]
    public async Task TheEntryIsFoundFromTheHandleOrTheAddressThePackRecorded()
    {
        var directory = new RecordingDirectory();

        await PackServing.EntryForAsync(directory, "@shop", CancellationToken.None);
        await PackServing.EntryForAsync(directory, "https://shop.example/", CancellationToken.None);
        await PackServing.EntryForAsync(directory, "shop.example", CancellationToken.None);
        await PackServing.EntryForAsync(directory, "not a source at all", CancellationToken.None);
        await PackServing.EntryForAsync(directory, "  ", CancellationToken.None);

        // A handle is looked up as a channel; an address as a website, never as a channel whose handle is "https"; and a
        // value that is neither is not looked up at all.
        Assert.Equal(["telegram:shop", "website:shop.example", "website:shop.example"], directory.Asked);
    }

    [Fact]
    public async Task AnAddressWithoutASchemeIsLookedUpAsAWebsiteAndNeverAsAChannel()
    {
        // The other side of the shape rule: a shop link a person pasted without a scheme still reaches the website parser,
        // and it must not also be offered to the channel parser, which would read "www" as a handle.
        var directory = new RecordingDirectory();

        await PackServing.EntryForAsync(directory, "www.shop.example/offers?page=2", CancellationToken.None);

        Assert.Equal(["website:shop.example"], directory.Asked);
    }

    private sealed class RecordingDirectory : ISupplierDirectory
    {
        public List<string> Asked { get; } = [];

        public Task<DirectoryEntry?> FindBySourceAsync(string identityKey, CancellationToken cancellationToken)
        {
            Asked.Add(identityKey);
            return Task.FromResult<DirectoryEntry?>(null);
        }

        public Task<IReadOnlyList<DirectoryEntry>> ListAsync(bool visibleOnly, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DirectoryEntry>>([]);

        public Task<DirectoryEntry?> FindAsync(string supplierId, CancellationToken cancellationToken) =>
            Task.FromResult<DirectoryEntry?>(null);

        public Task<bool> IsHiddenAsync(string supplierId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<SupplierSource?> AddSourceAsync(string supplierId, SourceKind kind, string value, SourceStatus status, DateTimeOffset? expiresAt, string? proposedBy, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SourceChange> SetSourceStatusAsync(string supplierId, string identityKey, SourceStatus status, DateTimeOffset? expiresAt, bool reauthorising, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> SetVisibilityAsync(string supplierId, SupplierVisibility visibility, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SupplierAudit>> AuditAsync(string supplierId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierAudit>>([]);
    }
}
