namespace PushDaLimits.Core.TestProfiles;

public sealed class TestProfileOperationException : Exception
{
    public TestProfileOperationException()
        : this("test.profile.operation_failed", "The test profile operation failed.")
    {
    }

    public TestProfileOperationException(string message)
        : this("test.profile.operation_failed", message)
    {
    }

    public TestProfileOperationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "test.profile.operation_failed";
    }

    public TestProfileOperationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
