namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentRequestClaim(
    string Token,
    ReadOnlyMemory<byte>? Payload,
    string? ErrorCode = null,
    string? ErrorMessage = null);
