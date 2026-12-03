using System.Text.RegularExpressions;

namespace PushDaLimits.Core.Configuration;

public sealed class AppConfigurationValidator
{
    private static readonly Regex ProjectIdPattern = new(
        "^[a-z0-9][a-z0-9-]{0,62}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public ConfigurationValidationResult Validate(AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var issues = new List<ConfigurationIssue>();
        if (configuration.SchemaVersion != AppConfiguration.CurrentSchemaVersion)
        {
            issues.Add(new ConfigurationIssue(
                "configuration.version.unsupported",
                $"Configuration version {configuration.SchemaVersion} is unsupported. Expected version {AppConfiguration.CurrentSchemaVersion}."));
        }

        if (configuration.Projects is null)
        {
            issues.Add(new ConfigurationIssue(
                "configuration.projects.missing",
                "The configuration must contain a projects collection."));
            return new ConfigurationValidationResult(issues);
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var repositories = new HashSet<string>(PathComparer);
        var exchangeDirectories = new HashSet<string>(PathComparer);

        foreach (var project in configuration.Projects)
        {
            if (project is null)
            {
                issues.Add(new ConfigurationIssue("project.entry.missing", "A project registration is empty."));
                continue;
            }

            ValidateId(project.Id, ids, issues);
            if (string.IsNullOrWhiteSpace(project.Name))
            {
                issues.Add(new ConfigurationIssue("project.name.required", "A project display name is required."));
            }

            var repositoryPath = ResolveExistingDirectory(project.RepositoryPath, "repository", project.Id, issues);
            var exchangePath = ResolveExistingDirectory(project.ExchangeDirectory, "exchange", project.Id, issues);

            if (repositoryPath is not null && !repositories.Add(repositoryPath))
            {
                issues.Add(new ConfigurationIssue(
                    "project.repository.duplicate",
                    $"Repository path is already registered: {repositoryPath}"));
            }

            if (exchangePath is not null && !exchangeDirectories.Add(exchangePath))
            {
                issues.Add(new ConfigurationIssue(
                    "project.exchange.duplicate",
                    $"Agent exchange directory is already registered: {exchangePath}"));
            }

            if (repositoryPath is not null
                && exchangePath is not null
                && PathComparer.Equals(repositoryPath, exchangePath))
            {
                issues.Add(new ConfigurationIssue(
                    "project.exchange.same-as-repository",
                    $"Project '{project.Id}' cannot use its repository root as the agent exchange directory."));
            }

            if (exchangePath is not null && IsFileSystemRoot(exchangePath))
            {
                issues.Add(new ConfigurationIssue(
                    "project.exchange.root",
                    $"Project '{project.Id}' cannot use a filesystem root as the agent exchange directory."));
            }
        }

        return new ConfigurationValidationResult(issues);
    }

    private static void ValidateId(
        string? id,
        HashSet<string> ids,
        ICollection<ConfigurationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            issues.Add(new ConfigurationIssue(
                "project.id.invalid",
                "Project IDs must start with a lowercase letter or digit and contain only lowercase letters, digits, or hyphens (up to 63 characters)."));
            return;
        }

        var validFormat = ProjectIdPattern.IsMatch(id);
        if (!ids.Add(id))
        {
            issues.Add(new ConfigurationIssue(
                "project.id.duplicate",
                $"Project ID is already registered: {id}"));
        }

        if (!validFormat)
        {
            issues.Add(new ConfigurationIssue(
                "project.id.invalid",
                "Project IDs must start with a lowercase letter or digit and contain only lowercase letters, digits, or hyphens (up to 63 characters)."));
        }
    }
    private static string? ResolveExistingDirectory(
        string? path,
        string pathKind,
        string? projectId,
        ICollection<ConfigurationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            issues.Add(new ConfigurationIssue(
                $"project.{pathKind}.required",
                $"Project '{projectId}' must specify a {pathKind} directory."));
            return null;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            issues.Add(new ConfigurationIssue(
                $"project.{pathKind}.absolute",
                $"Project '{projectId}' {pathKind} path must be absolute: {path}"));
            return null;
        }

        string fullPath;
        try
        {
            fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            issues.Add(new ConfigurationIssue(
                $"project.{pathKind}.invalid",
                $"Project '{projectId}' has an invalid {pathKind} path."));
            return null;
        }

        if (!Directory.Exists(fullPath))
        {
            issues.Add(new ConfigurationIssue(
                $"project.{pathKind}.missing",
                $"Project '{projectId}' {pathKind} directory does not exist: {fullPath}"));
        }

        return fullPath;
    }

    private static bool IsFileSystemRoot(string path)
    {
        var root = Path.GetPathRoot(path);
        if (root is null)
        {
            return false;
        }

        var normalizedRoot = Path.TrimEndingDirectorySeparator(root);
        return PathComparer.Equals(path, normalizedRoot);
    }
}
