namespace PushDaLimits.Core.TestProfiles;

public sealed record TestProfileExecution(
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    long DurationMilliseconds,
    int? ExitCode,
    TestProfileOutcome Outcome,
    string StandardOutput,
    string StandardError,
    bool OutputTruncated,
    string? ErrorCode,
    string? ErrorMessage);
