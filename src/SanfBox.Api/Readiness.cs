namespace SanfBox.Api;

/// <summary>
/// The answer a deployment check needs, kept apart from the endpoint so it can be tested without a host.
///
/// `/api/health` used to answer "ok" with nothing configured, which made a database-less instance look healthy to whatever
/// asked - and the person who trusts that answer is the one who then tells a customer the product is up. So readiness is a
/// separate question from liveness: liveness says the process is alive, readiness says the three things this app cannot serve
/// without are actually there, and names the one that is not.
/// </summary>
public static class Readiness
{
    /// <summary>
    /// Every part must hold. The reasons are written in the order they are checked, so the first line of a not-ready answer is
    /// the first thing to fix.
    /// </summary>
    public static Answer Of(bool configured, bool databaseAnswers, bool packFolderWritable)
    {
        var reasons = new List<string>(3);

        if (!configured)
        {
            reasons.Add("no settings: ConnectionStrings:SanfBox, Security:MasterKey and Accounts:OwnerEmail must all be set");
        }

        if (!databaseAnswers)
        {
            reasons.Add("the database did not answer");
        }

        if (!packFolderWritable)
        {
            reasons.Add("the pack folder cannot be written");
        }

        return new Answer(reasons.Count == 0, reasons, configured, databaseAnswers, packFolderWritable);
    }

    /// <summary>
    /// What the route answers. A record rather than an anonymous object so the test states the same shape the caller sees.
    /// </summary>
    public sealed record Answer(
        bool Ready,
        IReadOnlyList<string> Reasons,
        bool Configured,
        bool DatabaseAnswers,
        bool PackFolderWritable)
    {
        public string Status => Ready ? "ready" : "not-ready";
    }
}
