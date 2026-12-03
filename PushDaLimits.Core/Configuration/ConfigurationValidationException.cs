namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationException(IReadOnlyList<ConfigurationIssue> issues) : Exception(CreateMessage(issues)), IConfigurationResult
{
    public IReadOnlyList<ConfigurationIssue> Issues { get; } = issues;

    private static string CreateMessage(IReadOnlyList<ConfigurationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return string.Join(Environment.NewLine, issues.Select(issue => issue.Message));
    }
}
