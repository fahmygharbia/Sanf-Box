namespace SupplierPack.Domain.Channels;

/// <summary>The supplier behind a channel: what the channel's own bio publishes.</summary>
public sealed record SupplierIdentity(
    ChannelHandle Handle,
    string Title,
    string About,
    IReadOnlyList<SupplierContact> Contacts,
    string? PhotoUrl,
    int? SubscriberCount)
{
    public IReadOnlyList<SupplierContact> OfKind(ContactKind kind) =>
        [.. Contacts.Where(contact => contact.Kind == kind)];

    public bool PublishesAnyContact => Contacts.Count > 0;
}
