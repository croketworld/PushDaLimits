namespace PushDaLimits.Core.Git;

public enum GitFailureKind
{
    GitNotInstalled,
    RepositoryMissing,
    NotRepository,
    CommandFailed,
    Timeout
}
