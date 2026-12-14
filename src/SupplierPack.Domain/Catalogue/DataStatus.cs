namespace SupplierPack.Domain.Catalogue;

/// <summary>How much of a product row the channel actually published.</summary>
public enum DataStatus
{
    /// <summary>The post's text named the product.</summary>
    Text,

    /// <summary>Nothing but a picture: the row is a picture and a link.</summary>
    ImageOnly,

    /// <summary>The picture was read to recover the name, the code or the carton count.</summary>
    ImageRead,

    /// <summary>Something was read off the picture, but nothing a person should trust. A human names it.</summary>
    NeedsReview,
}
