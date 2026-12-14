namespace SanfBox.Domain.Channels;

/// <summary>The supplier behind a channel: what the channel's own bio publishes.</summary>
public sealed record SupplierIdentity(
    ChannelHandle Handle,
    string Title,
    string About,
    IReadOnlyList<SupplierContact> Contacts,
    string? PhotoUrl,
    int? SubscriberCount)
{
    /// <summary>The shop's own address when the supplier is a website rather than a channel.</summary>
    public string? Website { get; init; }

    /// <summary>Which shop platform the catalogue came from, when it came from a website.</summary>
    public SanfBox.Domain.Sources.StorePlatform? Platform { get; init; }

    /// <summary>Set when the shop carries text addressed to agents; shown to a reviewer, never acted on.</summary>
    public string? AgentDirectedNote { get; init; }

    public bool IsWebsite => Website is not null;

    public IReadOnlyList<SupplierContact> OfKind(ContactKind kind) =>
        [.. Contacts.Where(contact => contact.Kind == kind)];

    public bool PublishesAnyContact => Contacts.Count > 0;
}
