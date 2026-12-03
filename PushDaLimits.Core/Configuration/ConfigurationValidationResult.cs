namespace PushDaLimits.Core.Configuration;

public sealed class ConfigurationValidationResult
{
    public ConfigurationValidationResult(IReadOnlyList<ConfigurationIssue> issues)
    {
        Issues = issues;
    }

    public IReadOnlyList<ConfigurationIssue> Issues { get; }

    public bool IsValid => Issues.Count == 0;
}
