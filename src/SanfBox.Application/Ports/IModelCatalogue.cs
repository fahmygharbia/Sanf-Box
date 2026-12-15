namespace SanfBox.Application.Ports;

/// <summary>Where a model list came from, so the screen can say which one it is showing.</summary>
public enum ModelListSource
{
    /// <summary>Asked the provider with the key that is stored.</summary>
    Live,

    /// <summary>The provider could not be asked, so the list is the models its documentation names.</summary>
    Documented,
}

/// <summary>One model a provider offers, and whether it can read a picture.</summary>
public sealed record ModelChoice(string Id, string Label, bool SupportsVision, ModelListSource Source);

/// <summary>
/// The models a provider actually offers, asked of the provider with the stored key. Nothing here
/// invents a model: when the provider cannot be reached the list falls back to the documented ones and
/// says so.
/// </summary>
public interface IModelCatalogue
{
    Task<IReadOnlyList<ModelChoice>> ListAsync(string provider, CancellationToken cancellationToken);
}
