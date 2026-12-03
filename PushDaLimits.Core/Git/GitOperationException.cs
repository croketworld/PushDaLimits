namespace PushDaLimits.Core.Git;

public sealed class GitOperationException : Exception
{
    public GitOperationException(GitFailureKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public GitFailureKind Kind { get; }
}
