namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentRequestReceipt(
    int SchemaVersion,
    string OperationId,
    string? RequestId,
    string ProjectId,
    AgentRequestOutcome Outcome,
    string Code,
    string Message,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    string? HeadSha,
    string? StateMarkdownPath,
    string? StateJsonPath);
