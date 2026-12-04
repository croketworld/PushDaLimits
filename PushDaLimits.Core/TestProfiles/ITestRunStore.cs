namespace PushDaLimits.Core.TestProfiles;

public interface ITestRunStore
{
    Task<(string MarkdownPath, string JsonPath)> WriteAsync(
        string exchangeDirectory,
        TestRunRecord result,
        CancellationToken cancellationToken = default);
}
