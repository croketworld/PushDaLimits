namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationResult : IConfigurationResult
{
    public ConfigurationValidationResult(IList<ConfigurationIssue> issues)
    {
        Issues = issues;
    }

    public IList<ConfigurationIssue> Issues { get; }

    public bool IsValid => Issues.Count == 0;
}
