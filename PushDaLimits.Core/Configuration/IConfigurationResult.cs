namespace PushDaLimits.Core.Configuration
{
    public interface IConfigurationResult
    {
        IList<ConfigurationIssue> Issues { get; }
        bool IsValid => Issues == null || Issues.Count == 0;
    }
}
