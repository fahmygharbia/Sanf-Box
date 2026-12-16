namespace SanfBox.Domain.Posts;

/// <summary>
/// How much of a source one request may ask for. The caps are finite on purpose: a request that asks for ten years or a
/// hundred thousand posts is not a bigger read, it is an unbounded one, and the tool answers with the ceiling it works
/// inside rather than trying.
/// </summary>
public static class PackLimits
{
    public const int MaxDays = 365;

    public const int MaxPosts = 20000;

    public static int DefaultDays => MaxDays;

    public static int DefaultPosts => MaxPosts;

    /// <summary>The values a request is actually read with, or the sentence that says why it cannot be.</summary>
    public static bool TryNormalise(int? days, int? maxPosts, out int windowDays, out int posts, out string? refusal)
    {
        windowDays = days ?? MaxDays;
        posts = maxPosts ?? MaxPosts;
        refusal = null;

        if (windowDays < 1 || windowDays > MaxDays)
        {
            refusal = $"المدة لازم تكون من يوم لـ{MaxDays} يوم. الحد الأقصى اللي بنقراه في الطلب الواحد {MaxDays} يوم.";
            return false;
        }

        if (posts < 1 || posts > MaxPosts)
        {
            refusal = $"عدد البوستات لازم يكون من 1 لـ{MaxPosts}. الحد الأقصى اللي بنقراه في الطلب الواحد {MaxPosts} بوست.";
            return false;
        }

        return true;
    }
}
