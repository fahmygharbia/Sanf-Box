using System.Text;
using Microsoft.Extensions.Configuration;
using SanfBox.Application.Configuration;

namespace SanfBox.Infrastructure.Configuration;

/// <summary>Whether one setting is there, and why it is not usable. Never carries a value.</summary>
public sealed record SecretStatus(SecretRequirement Requirement, bool IsSet, string? Problem)
{
    public string State => IsSet ? "set" : "not set";
}

/// <summary>
/// Reads which of the catalog's settings are present, from configuration or the environment. It reports
/// set or not set and, when a value is present but the wrong shape, says what is wrong with the shape.
/// It never prints, logs or returns a value.
/// </summary>
public static class SecretStatusReader
{
    public static IReadOnlyList<SecretStatus> Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return [.. SecretCatalog.All.Select(requirement => Check(requirement, configuration[requirement.Name]))];
    }

    /// <summary>The missing required settings, named, for a message that tells the user what to do next.</summary>
    public static IReadOnlyList<string> Missing(IReadOnlyList<SecretStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);
        return [.. statuses.Where(status => status.Requirement.Required && !status.IsSet).Select(status => status.Requirement.Name)];
    }

    /// <summary>A line per setting: name, state, and what is wrong when something is.</summary>
    public static string Report(IReadOnlyList<SecretStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        var text = new StringBuilder();
        foreach (var status in statuses)
        {
            text.Append(status.Requirement.Name)
                .Append(": ")
                .Append(status.State);

            if (status.Requirement.Required)
            {
                text.Append(" (required)");
            }

            if (status.Problem is { Length: > 0 } problem)
            {
                text.Append(" - ").Append(problem);
            }

            text.Append('\n');
        }

        var missing = Missing(statuses);
        text.Append(missing.Count == 0
            ? "Every required setting is present."
            : "Missing: " + string.Join(", ", missing) + ". Fill them from appsettings.example.json or with dotnet user-secrets (docs/secrets.md).");

        return text.ToString();
    }

    private static SecretStatus Check(SecretRequirement requirement, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new SecretStatus(requirement, false, null);
        }

        if (requirement.Name == SecretCatalog.MasterKey)
        {
            if (!TryDecode(value, out var bytes))
            {
                return new SecretStatus(requirement, false, "not valid base64");
            }

            if (bytes.Length != 32)
            {
                return new SecretStatus(requirement, false, "decodes to " + bytes.Length + " bytes, and it must be exactly 32");
            }
        }

        return new SecretStatus(requirement, true, null);
    }

    private static bool TryDecode(string value, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }
}
