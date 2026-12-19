using System.Globalization;
using SanfBox.Application.Ports;

namespace SanfBox.Cli;

/// <summary>
/// The readiness check for the paid readers. Without a picture it says what the configuration holds and what the chain
/// will do with it, and sends nothing: that is the run to make before a key exists, because it proves the wiring while
/// the only missing piece is the key itself. With <c>--vision-live</c> and a picture it sends that one picture through the
/// same chain a build uses and prints what came back, so the first paid call answers a question rather than being the
/// question.
/// </summary>
public static class VisionCheckCommand
{
    public const string Usage =
        "  sanfbox --vision-check                  What the vision configuration says. Nothing is sent.\n"
        + "  sanfbox --vision-check --vision-live <image>\n"
        + "                                          Send that one picture through the chain. THIS SPENDS MONEY ONCE.\n";

    /// <summary>The line printed before a run that can spend, so nobody starts one by accident.</summary>
    public const string SpendingNotice =
        "note: this run sends one picture to the vision reader and it spends money on that request.";

    public static async Task<int> RunAsync(
        VisionOptions options,
        IProductVisionReader chain,
        TextWriter output,
        string? liveImage,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(output);

        var gemini = Configured(
            options.GeminiApiKey is { Length: > 0 },
            "api key",
            options.GeminiModel,
            options.Disabled,
            "gemini");

        var account = options.CloudflareAccountId is { Length: > 0 };
        var token = options.CloudflareApiToken is { Length: > 0 };
        var cloudflare = Configured(
            account && token,
            (account, token) switch
            {
                (false, false) => "account id and token",
                (false, true) => "account id",
                _ => "api token",
            },
            options.CloudflareModel,
            options.Disabled,
            "cloudflare");

        if (liveImage is null)
        {
            output.WriteLine("vision check: nothing is sent by this command unless --vision-live names a picture.");
            output.WriteLine();
            Line(output, "gemini", gemini);
            Line(output, "cloudflare", cloudflare);
            output.WriteLine();
            output.WriteLine("chain: " + chain.Name);
            output.WriteLine(
                "budget: " + options.MaxCallsPerDay.ToString(CultureInfo.InvariantCulture) + " calls a day and "
                + options.MaxConcurrentCalls.ToString(CultureInfo.InvariantCulture) + " at a time, per provider");
            output.WriteLine();

            var ready = new[] { gemini, cloudflare }.Where(provider => provider.Ready).Select(provider => provider.Name).ToList();
            output.WriteLine(ready.Count > 0
                ? "ready: " + string.Join(", ", ready) + " can be called once a build asks for a paid read."
                : "ready: nothing. No provider has its key, so the posts are read locally and nothing is spent - the only thing missing is the key.");

            return 0;
        }

        if (!File.Exists(liveImage))
        {
            output.WriteLine("no such picture: " + liveImage);
            return 2;
        }

        output.WriteLine(SpendingNotice);
        var bytes = await File.ReadAllBytesAsync(liveImage, cancellationToken).ConfigureAwait(false);
        output.WriteLine(
            "picture: " + liveImage + " (" + bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes, " + Mime(liveImage) + ")");
        output.WriteLine("chain: " + chain.Name);

        var reading = await chain
            .ReadAsync([new VisionImage(bytes, Mime(liveImage))], null, cancellationToken)
            .ConfigureAwait(false);

        if (reading.Failure is { Length: > 0 } failure)
        {
            output.WriteLine("refused: " + failure + (reading.QuotaExhausted ? " (quota exhausted)" : string.Empty));
            return 1;
        }

        output.WriteLine(
            "read: " + reading.Products.Count.ToString(CultureInfo.InvariantCulture) + " product(s) by " + reading.Model);
        foreach (var product in reading.Products)
        {
            output.WriteLine(
                "  name='" + (product.Name ?? string.Empty) + "' sku='" + (product.Sku ?? string.Empty)
                + "' price=" + (product.Price?.ToString(CultureInfo.InvariantCulture) ?? "none")
                + " confidence=" + product.Confidence.ToString("F2", CultureInfo.InvariantCulture));
        }

        return reading.Products.Count > 0 ? 0 : 1;
    }

    /// <summary>One provider's line: whether its key is there, what it would call, and whether it is switched off.</summary>
    private static void Line(TextWriter output, string name, Provider provider)
    {
        output.WriteLine(
            name.PadRight(11) + " key: " + (provider.Missing is null ? "set" : "missing (" + provider.Missing + ")")
            + "   model: " + provider.Model
            + "   " + (provider.Disabled ? "switched off in configuration" : "enabled"));
    }

    private static Provider Configured(bool hasKey, string missing, string model, IReadOnlyList<string> disabled, string name)
    {
        var off = disabled.Any(entry => string.Equals(entry, name, StringComparison.OrdinalIgnoreCase));
        return new Provider(name, hasKey ? null : missing, model, off);
    }

    private static string Mime(string file) =>
        Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/jpeg",
        };

    /// <summary>What the configuration says about one provider. The key itself never leaves configuration.</summary>
    private sealed record Provider(string Name, string? Missing, string Model, bool Disabled)
    {
        public bool Ready => Missing is null && !Disabled;
    }
}
