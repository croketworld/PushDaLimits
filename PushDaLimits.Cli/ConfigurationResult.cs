using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Cli
{
    internal class ConfigurationResult : IConfigurationResult
    {
       
        public ConfigurationResult(string code, string message, Exception ex){
            Issues = new List<ConfigurationIssue>();
            Issues.Add(new ConfigurationIssue(code, message + Environment.NewLine + ex.Message));
        }

        public IList<ConfigurationIssue> Issues { get; }
        public bool IsValid => Issues == null || Issues.Count == 0;
    }
}
