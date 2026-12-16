using Microsoft.Extensions.Options;

namespace SanfBox.Api.Security;

/// <summary>
/// The switches that keep an unreleased commercial feature dark. Every one of them is off unless an operator
/// turns it on, and the check happens in the API, not only on the screen: a control that is hidden but still
/// reachable is not a disabled feature.
/// </summary>
public sealed class FeatureOptions
{
    public const string SectionName = "Features";

    /// <summary>The commercial launch as a whole. Off means the sale surfaces answer as if they did not exist.</summary>
    public bool Commercial { get; set; }

    /// <summary>The public supplier directory. Off keeps every source private to the account that added it.</summary>
    public bool PublicDirectory { get; set; }

    /// <summary>XLSX output. Off leaves the two formats that exist today.</summary>
    public bool XlsxExport { get; set; }

    /// <summary>Supplier self-service accounts. Off means suppliers cannot create or publish anything.</summary>
    public bool SupplierSelfService { get; set; }

    /// <summary>Ratings and reviews. Off by default, and the plan forbids building them during the pilot.</summary>
    public bool Ratings { get; set; }

    /// <summary>True only when the named feature was deliberately switched on.</summary>
    public bool IsEnabled(string feature) => feature switch
    {
        nameof(Commercial) => Commercial,
        nameof(PublicDirectory) => PublicDirectory,
        nameof(XlsxExport) => XlsxExport,
        nameof(SupplierSelfService) => SupplierSelfService,
        nameof(Ratings) => Ratings,

        // An unknown name is not a feature that happens to be on: it is a mistake, and it stays shut.
        _ => false,
    };
}

/// <summary>Gates a route behind a feature switch, so a dark feature answers as if the route were absent.</summary>
public static class FeatureGate
{
    public static TBuilder RequireFeature<TBuilder>(this TBuilder builder, string feature)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(async (context, next) =>
        {
            var options = context.HttpContext.RequestServices.GetRequiredService<IOptions<FeatureOptions>>().Value;
            if (options.IsEnabled(feature))
            {
                return await next(context).ConfigureAwait(false);
            }

            // 404, not 403: a feature that is not released should not confirm that it exists.
            return Results.NotFound(new { error = "الخاصية دي مش متاحة." });
        });

        return builder;
    }
}
