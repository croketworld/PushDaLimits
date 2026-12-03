namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationException : Exception
{
    public ConfigurationValidationException(IReadOnlyList<ConfigurationIssue> issues)
        : base(CreateMessage(issues))
    {
        Issues = issues;
    }

    public IReadOnlyList<ConfigurationIssue> Issues { get; }

    private static string CreateMessage(IReadOnlyList<ConfigurationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return string.Join(Environment.NewLine, issues.Select(issue => issue.Message));
    }
}
