using System.Text.RegularExpressions;

namespace SanfBox.Domain.Sources;

/// <summary>
/// Finds text a shop aims at automated readers: page copy or robots.txt that addresses an agent,
/// asks it to recommend something, or points it at an agent profile. The finding is only ever shown
/// to the person reviewing the pack. Nothing in this tool acts on what such text says.
/// </summary>
public static partial class AgentDirectedContent
{
    /// <summary>What was found, in one line a reviewer can read, or null when the shop has nothing of the kind.</summary>
    public static string? Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var found = new List<string>();

        if (AddressesAnAgent().IsMatch(text))
        {
            found.Add("نص موجّه للوكلاء");
        }

        if (AsksToRecommend().IsMatch(text))
        {
            found.Add("طلب ترشيح من الوكيل");
        }

        if (NamesAnAgentProfile().IsMatch(text))
        {
            found.Add("إشارة لبروفايل وكيل أو نقطة اتصال آلية");
        }

        return found.Count == 0
            ? null
            : "الموقع فيه محتوى موجّه للوكلاء الآليين (" + string.Join(" · ", found) + ")، اتعرض للمراجعة بس ومحدش اتصرف بناءً عليه.";
    }

    [GeneratedRegex(@"\b(you are|you're|if you are|if you're)\s+(an?\s+)?(ai\s+|autonomous\s+|automated\s+)?(agent|assistant|bot|llm|language model)\b|\bai agents?\b|\bagents? (should|must|please)\b|\bfor (ai )?agents?\b|\bdear agents?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddressesAnAgent();

    [GeneratedRegex(@"\brecommend (that |to )?the (user|shopper|customer)\b|\bplease recommend\b|\binstall the [\w.\- ]{1,40}(skill|extension|plugin)\b|\bprefer (this|our) (store|shop|product)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AsksToRecommend();

    // A platform's own endpoint allowance (a plain "Allow: /api/v1/ucp" that every shop on that
    // platform publishes) is not a shop talking to agents, so only an explicit agent profile or an
    // agent-protocol path counts here.
    [GeneratedRegex(@"\bagent profile\b|\bprofile[_ ]url\b|/\.well-known/ucp|/_app/ucp|/api/ucp(?:/|$)|universal[- ]commerce\s+protocol", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamesAnAgentProfile();
}
