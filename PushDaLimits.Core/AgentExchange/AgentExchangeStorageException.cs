namespace PushDaLimits.Core.AgentExchange;

public sealed class AgentExchangeStorageException : Exception
{
    public AgentExchangeStorageException()
        : this("Agent exchange storage failed.")
    {
    }

    public AgentExchangeStorageException(string message)
        : base(message)
    {
    }

    public AgentExchangeStorageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
