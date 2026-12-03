namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentStateSyncResult(
    AgentStateReport Report,
    string MarkdownPath,
    string JsonPath);
