namespace SanfBox.Application.Email;

/// <summary>
/// The reset email as an admin edits it: subject, body and button, with placeholders the sender fills.
/// Nothing about it is a string in the code.
/// </summary>
public sealed record EmailTemplate(string Subject, string Body, string ButtonLabel)
{
    public const string ResetName = "password-reset";

    /// <summary>What the sender replaces. Anything else in the template is left exactly as written.</summary>
    public static IReadOnlyList<string> Placeholders { get; } = ["{{name}}", "{{email}}", "{{link}}", "{{expires}}"];

    public static EmailTemplate Default { get; } = new(
        "إعادة تعيين كلمة السر - Sanf Box",
        "أهلاً {{name}},\n\nوصلنا طلب لإعادة تعيين كلمة السر لحسابك ({{email}}).\nاللينك صالح لمدة {{expires}}.\n\nلو مش إنت اللي طلبت، اتجاهل الإيميل ده.",
        "اختار كلمة سر جديدة");

    /// <summary>Renders the template. Only the named placeholders are replaced, never the whole text.</summary>
    public string RenderBody(string name, string email, string link, string expires) =>
        Body
            .Replace("{{name}}", name, StringComparison.Ordinal)
            .Replace("{{email}}", email, StringComparison.Ordinal)
            .Replace("{{link}}", link, StringComparison.Ordinal)
            .Replace("{{expires}}", expires, StringComparison.Ordinal);
}
