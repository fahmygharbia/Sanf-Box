using SanfBox.Domain.Extraction;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A supplier channel writes greetings and offers between its products. None of those is a product, and
/// the classifier has to say so without swallowing a real product whose caption opens with a greeting.
/// </summary>
public sealed class PostKindTests
{
    [Theory]
    [InlineData("اهلا بيكم في قناتنا، نورتوا")]
    [InlineData("أهلاً وسهلاً بكم من جديد")]
    [InlineData("السلام عليكم ورحمة الله وبركاته")]
    public void AGreetingIsNotAProduct(string text) =>
        Assert.Equal(PostKind.Greeting, PostKindClassifier.Classify(text));

    [Theory]
    [InlineData("عرض اليوم خصم 20%")]
    [InlineData("عرض خاص لفترة محدودة")]
    [InlineData("تخفيضات بمناسبة الافتتاح")]
    public void ABareOfferIsNotAProduct(string text) =>
        Assert.Equal(PostKind.Offer, PostKindClassifier.Classify(text));

    [Theory]
    [InlineData("كرسي استحمام سيليكون للاطفال\nسعر الجمله 440 ج")]
    [InlineData("أهلاً بيكم، عرض على كرسي الاستحمام 440 ج")]
    [InlineData("سرير اطفال كود S300")]
    public void AProductIsAProductEvenUnderAGreeting(string text) =>
        Assert.Equal(PostKind.Product, PostKindClassifier.Classify(text));

    [Fact]
    public void APostWithNoTextIsLeftToItsPicture() =>
        Assert.Equal(PostKind.Product, PostKindClassifier.Classify(null));
}
