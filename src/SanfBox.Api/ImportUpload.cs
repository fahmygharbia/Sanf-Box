using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using SanfBox.Domain.Importing;

namespace SanfBox.Api;

/// <summary>
/// The upload ceiling, applied at every layer that can refuse before a byte is allocated. The framework's form limit is
/// the outermost one, the request's own body ceiling is the next, a declared length is checked before the body is read
/// at all, and the read itself stops at the cap for an upload that declares nothing. Any one of these alone leaves a
/// way past it, which is why they are together and why the number is in one place.
/// </summary>
public static class ImportUpload
{
    public const long DefaultCap = 25L * 1024 * 1024;

    /// <summary>The ceiling in force. Set once at startup from configuration, 25 MiB when nothing says otherwise.</summary>
    public static long Cap { get; private set; } = DefaultCap;

    public static string TooLargeSentence => $"الملف أكبر من الحد المسموح ({Cap / (1024 * 1024)} ميجابايت). قسّمه على ملفات أصغر.";

    /// <summary>The framework refuses a multipart body past this before the endpoint sees it.</summary>
    public static void Configure(IServiceCollection services, long cap = DefaultCap)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        Cap = cap;

        services.Configure<FormOptions>(options =>
        {
            options.MultipartBodyLengthLimit = cap;
            options.ValueLengthLimit = (int)Math.Min(cap, int.MaxValue);
            options.MultipartHeadersLengthLimit = 64 * 1024;
        });
    }

    /// <summary>True when the request says up front that it is bigger than the cap, so it can be answered without reading.</summary>
    public static bool DeclaresTooMuch(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.ContentLength is { } declared && declared > Cap;
    }

    /// <summary>The per-request body ceiling, set before anything is read.</summary>
    public static void CapBody(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = Cap;
        }
    }
}
