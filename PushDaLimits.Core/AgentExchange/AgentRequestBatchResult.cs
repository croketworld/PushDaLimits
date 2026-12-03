namespace PushDaLimits.Core.AgentExchange;

public sealed record AgentRequestBatchResult(
    IReadOnlyList<AgentRequestProcessingItem> Items,
    bool MorePending);
