namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationResult : IConfigurationResult
{
    public ConfigurationValidationResult(IReadOnlyList<ConfigurationIssue> issues)
    {
        Issues = issues;
    }

    public IReadOnlyList<ConfigurationIssue> Issues { get; }

    public bool IsValid => Issues.Count == 0;
}
