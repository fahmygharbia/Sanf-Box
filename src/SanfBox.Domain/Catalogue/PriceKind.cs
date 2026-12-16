namespace SanfBox.Domain.Catalogue;

/// <summary>What a price is for. A carton price and a unit price are different facts about the same offer.</summary>
public enum PriceKind
{
    /// <summary>What one piece costs.</summary>
    Unit,

    /// <summary>What one carton costs.</summary>
    Carton,

    Wholesale,
    Retail,
    Online,

    /// <summary>A price that applies between two quantities, never one number for a band.</summary>
    Volume,

    /// <summary>A price for a stated audience, such as a reseller or a member price.</summary>
    Audience,

    /// <summary>A number printed without saying what it buys. Kept, never promoted to a unit price.</summary>
    Unknown,
}
