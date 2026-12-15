using System.Xml.Linq;
using Microsoft.Extensions.Configuration;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The configuration the migration tools see. A design-time factory runs instead of the host, so there is no
/// host configuration to borrow: this builds the same roots the API reads, in the same order, from the API's
/// own folder. The environment variable still wins, because that is how a build machine sets one.
/// </summary>
internal static class DesignTimeConfiguration
{
    public const string ConnectionStringName = "SanfBox";
    public const string EnvironmentVariable = "SANF_DB_CONNECTION";

    /// <summary>The connection string, or a failure that names the two places it could have come from.</summary>
    public static string ConnectionString()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment;
        }

        var fromConfiguration = Configuration().GetConnectionString(ConnectionStringName);
        if (!string.IsNullOrWhiteSpace(fromConfiguration))
        {
            return fromConfiguration;
        }

        throw new InvalidOperationException(
            "No database connection string is configured, so the migration tools have nothing to reach."
            + Environment.NewLine
            + "Set it in the API's user secrets:"
            + Environment.NewLine
            + "  dotnet user-secrets set \"ConnectionStrings:SanfBox\" \"Server=localhost;Database=SanfBox;User Id=sa;Password=your-password;TrustServerCertificate=True\" --project src/SanfBox.Api"
            + Environment.NewLine
            + "or set the " + EnvironmentVariable + " environment variable. docs/secrets.md has both.");
    }

    private static IConfigurationRoot Configuration()
    {
        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Development";

        var builder = new ConfigurationBuilder();
        var apiProject = ApiProjectDirectory();
        if (apiProject is not null)
        {
            builder.SetBasePath(apiProject)
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings." + environmentName + ".json", optional: true);

            var userSecretsId = UserSecretsId(Path.Combine(apiProject, "SanfBox.Api.csproj"));
            if (userSecretsId is not null)
            {
                builder.AddUserSecrets(userSecretsId);
            }
        }

        return builder.AddEnvironmentVariables().Build();
    }

    /// <summary>The API project's folder, found by walking up from where the tools run to the repository root.</summary>
    private static string? ApiProjectDirectory()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "src", "SanfBox.Api");
                if (File.Exists(Path.Combine(candidate, "SanfBox.Api.csproj")))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? UserSecretsId(string projectFile)
    {
        if (!File.Exists(projectFile))
        {
            return null;
        }

        var id = XDocument.Load(projectFile)
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "UserSecretsId")
            ?.Value.Trim();

        return string.IsNullOrWhiteSpace(id) ? null : id;
    }
}
