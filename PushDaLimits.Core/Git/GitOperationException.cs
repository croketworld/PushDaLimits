namespace PushDaLimits.Core.Git;

public sealed class GitOperationException : Exception
{
    public GitOperationException(GitFailureKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    public GitFailureKind Kind { get; }

    public GitOperationException()
        : this(GitFailureKind.CommandFailed, "Git operation failed.")
    {
    }

    public GitOperationException(string message)
        : this(GitFailureKind.CommandFailed, message)
    {
    }

    public GitOperationException(string message, Exception innerException)
        : this(GitFailureKind.CommandFailed, message, innerException)
    {
    }
}
