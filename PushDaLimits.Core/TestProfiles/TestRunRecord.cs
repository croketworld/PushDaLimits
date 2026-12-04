namespace PushDaLimits.Core.TestProfiles;

public sealed record TestRunRecord(
    int SchemaVersion,
    string RunId,
    string ProjectId,
    string ProfileId,
    string TestedHeadSha,
    string? CurrentHeadSha,
    bool IsStale,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    long DurationMilliseconds,
    int? ExitCode,
    TestProfileOutcome Outcome,
    string StandardOutput,
    string StandardError,
    bool OutputTruncated,
    string? ErrorCode,
    string? ErrorMessage,
    string? MarkdownPath,
    string? JsonPath);
