namespace PushDaLimits.Core.AgentExchange;

public sealed class AgentRequestParseException : Exception
{
    public AgentRequestParseException()
        : this("request.invalid", "The agent request is invalid.")
    {
    }

    public AgentRequestParseException(string message)
        : this("request.invalid", message)
    {
    }

    public AgentRequestParseException(string message, Exception innerException)
        : this("request.invalid", message, innerException)
    {
    }

    public AgentRequestParseException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public AgentRequestParseException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}
