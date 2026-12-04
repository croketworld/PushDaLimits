using System.Text.RegularExpressions;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Core.Configuration;

public static class AppConfigurationValidator
{
    private static readonly Regex ProjectIdPattern = new(
        "^[a-z0-9][a-z0-9-]{0,62}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly Regex EnvironmentVariablePattern = new(
        "^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static ConfigurationValidationResult Validate(AppConfiguration configuration)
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

            ValidateAllowedAgentActions(project.AllowedAgentActions, project.Id, issues);

            var repositoryPath = ResolveExistingDirectory(project.RepositoryPath, "repository", project.Id, issues);
            var exchangePath = ResolveExistingDirectory(project.ExchangeDirectory, "exchange", project.Id, issues);
            ValidateTestProfiles(project, repositoryPath, issues);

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
        List<ConfigurationIssue> issues)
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

    private static void ValidateAllowedAgentActions(
        IReadOnlyList<string>? actions,
        string? projectId,
        List<ConfigurationIssue> issues)
    {
        if (actions is null)
        {
            issues.Add(new ConfigurationIssue(
                "project.agent-actions.missing",
                $"Project '{projectId}' must contain an agent action allowlist."));
            return;
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (string.IsNullOrWhiteSpace(action)
                || action.Length > 64
                || action.Any(character => !(char.IsAsciiLetterLower(character) || character == '-')))
            {
                issues.Add(new ConfigurationIssue(
                    "project.agent-action.invalid",
                    $"Project '{projectId}' contains an invalid agent action name."));
            }
            else if (!known.Add(action))
            {
                issues.Add(new ConfigurationIssue(
                    "project.agent-action.duplicate",
                    $"Project '{projectId}' contains a duplicate agent action."));
            }
        }
    }

    private static void ValidateTestProfiles(
        ProjectRegistration project,
        string? repositoryPath,
        List<ConfigurationIssue> issues)
    {
        var profiles = project.TestProfiles;
        if (profiles is null)
        {
            issues.Add(new ConfigurationIssue("test-profile.list.missing", $"Project '{project.Id}' must contain a test profile list."));
            return;
        }

        if (profiles.Count > 100)
        {
            issues.Add(new ConfigurationIssue("test-profile.count.exceeded", $"Project '{project.Id}' cannot define more than 100 test profiles."));
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            if (profile is null)
            {
                issues.Add(new ConfigurationIssue("test-profile.entry.missing", $"Project '{project.Id}' contains an empty test profile."));
                continue;
            }

            ValidateTestProfileId(profile, project.Id, ids, issues);
            ValidateTestExecutable(profile, project.Id, issues);
            ValidateTestArguments(profile, project.Id, issues);
            ValidateTestWorkingDirectory(profile, project.Id, repositoryPath, issues);
            ValidateTestTimeout(profile, project.Id, issues);
            ValidateTestOutputLimit(profile, project.Id, issues);
            ValidateTestEnvironment(profile, project.Id, issues);
        }
    }

    private static void ValidateTestProfileId(
        TestProfileRegistration profile,
        string projectId,
        HashSet<string> ids,
        List<ConfigurationIssue> issues)
    {
        if (string.IsNullOrEmpty(profile.Id)
            || profile.Id.Length > 63
            || !(char.IsAsciiLetterLower(profile.Id[0]) || char.IsAsciiDigit(profile.Id[0]))
            || profile.Id.Any(character => !(char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')))
        {
            issues.Add(new ConfigurationIssue("test-profile.id.invalid", $"Project '{projectId}' contains an invalid test profile ID."));
            return;
        }

        if (!ids.Add(profile.Id))
        {
            issues.Add(new ConfigurationIssue("test-profile.id.duplicate", $"Project '{projectId}' contains duplicate test profile IDs."));
        }
    }

    private static void ValidateTestExecutable(TestProfileRegistration profile, string projectId, List<ConfigurationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(profile.Executable)
            || profile.Executable.Length > 2_048
            || profile.Executable.Any(char.IsControl))
        {
            issues.Add(new ConfigurationIssue("test-profile.executable.invalid", $"Project '{projectId}' contains a test profile with an invalid executable."));
        }
    }

    private static void ValidateTestArguments(TestProfileRegistration profile, string projectId, List<ConfigurationIssue> issues)
    {
        if (profile.Arguments is null
            || profile.Arguments.Count > TestProfileRegistration.MaximumArguments
            || profile.Arguments.Any(argument => argument is null || argument.Length > 8_192 || argument.Any(char.IsControl)))
        {
            issues.Add(new ConfigurationIssue("test-profile.arguments.invalid", $"Project '{projectId}' contains invalid test profile arguments."));
        }
    }

    private static void ValidateTestWorkingDirectory(
        TestProfileRegistration profile,
        string projectId,
        string? repositoryPath,
        List<ConfigurationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(profile.WorkingDirectory)
            || profile.WorkingDirectory.Length > 512
            || profile.WorkingDirectory.Any(char.IsControl)
            || Path.IsPathRooted(profile.WorkingDirectory)
            || HasParentSegment(profile.WorkingDirectory)
            || repositoryPath is null)
        {
            issues.Add(new ConfigurationIssue("test-profile.working-directory.invalid", $"Project '{projectId}' contains an invalid project-relative test working directory."));
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(profile.WorkingDirectory, repositoryPath);
            var prefix = Path.TrimEndingDirectorySeparator(repositoryPath) + Path.DirectorySeparatorChar;
            var isRepositoryRoot = PathComparer.Equals(Path.TrimEndingDirectorySeparator(fullPath), Path.TrimEndingDirectorySeparator(repositoryPath));
            if ((!isRepositoryRoot && !fullPath.StartsWith(prefix, PathComparison)) || !Directory.Exists(fullPath) || HasReparsePointInPath(repositoryPath, fullPath))
            {
                issues.Add(new ConfigurationIssue("test-profile.working-directory.invalid", $"Project '{projectId}' test working directories must exist inside the registered repository and cannot traverse reparse points."));
            }
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            issues.Add(new ConfigurationIssue("test-profile.working-directory.invalid", $"Project '{projectId}' contains an invalid project-relative test working directory."));
        }
    }

    private static void ValidateTestTimeout(TestProfileRegistration profile, string projectId, List<ConfigurationIssue> issues)
    {
        if (profile.TimeoutSeconds is < 1 or > TestProfileRegistration.MaximumTimeoutSeconds)
        {
            issues.Add(new ConfigurationIssue("test-profile.timeout.invalid", $"Project '{projectId}' test profile timeouts must be from 1 to {TestProfileRegistration.MaximumTimeoutSeconds} seconds."));
        }
    }

    private static void ValidateTestOutputLimit(TestProfileRegistration profile, string projectId, List<ConfigurationIssue> issues)
    {
        if (profile.MaximumOutputCharacters is < TestProfileRegistration.MinimumMaximumOutputCharacters or > TestProfileRegistration.MaximumMaximumOutputCharacters)
        {
            issues.Add(new ConfigurationIssue("test-profile.output-limit.invalid", $"Project '{projectId}' test output limits must be from {TestProfileRegistration.MinimumMaximumOutputCharacters} to {TestProfileRegistration.MaximumMaximumOutputCharacters} characters per stream."));
        }
    }

    private static void ValidateTestEnvironment(TestProfileRegistration profile, string projectId, List<ConfigurationIssue> issues)
    {
        if (profile.AllowedEnvironmentVariables is null
            || profile.AllowedEnvironmentVariables.Count > TestProfileRegistration.MaximumEnvironmentVariables)
        {
            issues.Add(new ConfigurationIssue("test-profile.environment.invalid", $"Project '{projectId}' contains an invalid environment variable allowlist."));
            return;
        }

        var names = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var name in profile.AllowedEnvironmentVariables)
        {
            if (string.IsNullOrEmpty(name) || !EnvironmentVariablePattern.IsMatch(name))
            {
                issues.Add(new ConfigurationIssue("test-profile.environment.invalid", $"Project '{projectId}' contains an invalid environment variable name."));
            }
            else if (!names.Add(name))
            {
                issues.Add(new ConfigurationIssue("test-profile.environment.duplicate", $"Project '{projectId}' contains a duplicate environment variable name."));
            }
        }
    }

    private static bool HasParentSegment(string path) =>
        path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment == "..");

    private static bool HasReparsePointInPath(string root, string path)
    {
        var current = Path.TrimEndingDirectorySeparator(path);
        var normalizedRoot = Path.TrimEndingDirectorySeparator(root);
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (PathComparer.Equals(current, normalizedRoot))
            {
                return false;
            }

            current = Directory.GetParent(current)?.FullName
                ?? throw new IOException("The test working directory path is not inside the repository.");
        }
    }

    private static string? ResolveExistingDirectory(
        string? path,
        string pathKind,
        string? projectId,
        List<ConfigurationIssue> issues)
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
