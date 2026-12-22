using Microsoft.AspNetCore.Mvc;
using SanfBox.Infrastructure.Images;

namespace SanfBox.Api;

/// <summary>The OCR readiness endpoint only receives the probe service, never request data for executable options.</summary>
internal static class OcrReadinessEndpoint
{
    public static async Task<IResult> GetAsync([FromServices] OcrProbe probe, CancellationToken cancellationToken)
    {
        var readiness = await probe.CheckAsync(cancellationToken).ConfigureAwait(false);
        return Results.Ok(new
        {
            ready = readiness.Ready,
            binaryFound = readiness.BinaryFound,
            languages = readiness.Languages,
            missingLanguages = readiness.MissingLanguages,
            detail = readiness.Detail,
        });
    }
}
