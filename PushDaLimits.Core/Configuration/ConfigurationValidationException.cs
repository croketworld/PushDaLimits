namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationException(IList<ConfigurationIssue> issues) : Exception(CreateMessage(issues)), IConfigurationResult
{
    public IList<ConfigurationIssue> Issues { get; } = issues;

    private static string CreateMessage(IList<ConfigurationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return string.Join(Environment.NewLine, issues.Select(issue => issue.Message));
    }
}
