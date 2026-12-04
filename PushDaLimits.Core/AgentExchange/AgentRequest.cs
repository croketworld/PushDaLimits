namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentRequest(
    int SchemaVersion,
    string RequestId,
    string ProjectId,
    string Action,
    string Branch,
    string ExpectedHeadSha,
    DateTimeOffset CreatedAtUtc,
    string? Profile = null);
