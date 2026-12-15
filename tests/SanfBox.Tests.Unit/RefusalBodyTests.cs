using System.Text.Json;

using Microsoft.AspNetCore.Http;

using SanfBox.Api;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The body of a refusal, which the screen depends on. The private-channel panel only appears when the
/// response carries the reason beside the sentence: without it the screen falls back to a bare line of
/// red text and the panel is invisible, which no other test would notice.
/// </summary>
public sealed class RefusalBodyTests
{
    private const string Sentence =
        "القناة دي خاصة، ومفيش عندنا وصول ليها. استخراج المنتجات بيشتغل على القنوات العامة بس، ومش بنحاول ننضم للقناة ولا بنبعت طلب انضمام.";

    [Fact]
    public void APrivateChannelRefusalCarriesItsReasonAndTheSentence()
    {
        var body = Serialize(new PackBuildOutcome(null, Sentence, StatusCodes.Status400BadRequest, "channel-private"));

        Assert.Equal("channel-private", body.GetProperty("reason").GetString());
        Assert.Equal(Sentence, body.GetProperty("error").GetString());
    }

    [Fact]
    public void EveryOtherRefusalCarriesNoReason()
    {
        var body = Serialize(new PackBuildOutcome(null, "اسم القناة من ٥ لـ ٣٢ حرف.", StatusCodes.Status400BadRequest));

        Assert.Equal(JsonValueKind.Null, body.GetProperty("reason").ValueKind);
        Assert.Equal("اسم القناة من ٥ لـ ٣٢ حرف.", body.GetProperty("error").GetString());
    }

    private static JsonElement Serialize(PackBuildOutcome outcome) =>
        JsonDocument.Parse(JsonSerializer.Serialize(PackBuildResponse.Refusal(outcome))).RootElement;
}
