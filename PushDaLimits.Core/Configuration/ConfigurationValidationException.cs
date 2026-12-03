namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationException : Exception
{
    public ConfigurationValidationException(IList<ConfigurationIssue> issues)
        : base(CreateMessage(issues))
    {
        Issues = issues;
    }

    public ConfigurationValidationException()
        : this([new ConfigurationIssue("configuration.invalid", "Configuration validation failed.")])
    {
    }

    public ConfigurationValidationException(string message)
        : this([new ConfigurationIssue("configuration.invalid", message)])
    {
    }

    public ConfigurationValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Issues = [new ConfigurationIssue("configuration.invalid", message)];
    }

    public IList<ConfigurationIssue> Issues { get; }

    private static string CreateMessage(IList<ConfigurationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        return string.Join(Environment.NewLine, issues.Select(issue => issue.Message));
    }

}
