namespace PushDaLimits.Core.TestProfiles;

public interface ITestProfileRunner
{
    Task<TestProfileExecution> RunAsync(
        TestProfileRegistration profile,
        string workingDirectory,
        CancellationToken cancellationToken = default);
}
