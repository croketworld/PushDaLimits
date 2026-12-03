namespace PushDaLimits.Infrastructure.Git;

public sealed record GitCommandResult(int ExitCode, string StandardOutput, string StandardError);
