namespace PushDaLimits.Core.AgentExchange;

public interface IAgentExchangeStore
{
    IDisposable AcquireProjectLock(
        string exchangeDirectory,
        CancellationToken cancellationToken = default);

    Task<AgentRequestClaim?> ClaimNextAsync(
        string exchangeDirectory,
        CancellationToken cancellationToken = default);

    Task<bool> HasPendingAsync(
        string exchangeDirectory,
        CancellationToken cancellationToken = default);

    Task<AgentRequestReceipt?> FindReceiptAsync(
        string exchangeDirectory,
        string requestId,
        CancellationToken cancellationToken = default);

    Task WriteReceiptAsync(
        string exchangeDirectory,
        AgentRequestReceipt receipt,
        CancellationToken cancellationToken = default);

    Task MoveToTerminalAsync(
        string exchangeDirectory,
        string token,
        bool succeeded,
        CancellationToken cancellationToken = default);

    Task<(string MarkdownPath, string JsonPath)> WriteStateReportAsync(
        string exchangeDirectory,
        AgentStateReport report,
        CancellationToken cancellationToken = default);
}
