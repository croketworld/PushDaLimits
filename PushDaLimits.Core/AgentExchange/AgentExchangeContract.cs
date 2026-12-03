namespace PushDaLimits.Core.AgentExchange;

public static class AgentExchangeContract
{
    public const int CurrentSchemaVersion = 1;
    public const int MaximumRequestBytes = 64 * 1024;
    public const int MaximumRequestsPerBatch = 100;
    public const string RequestHeader = "<!-- pushdalimits-request:v1";
    public const string RequestMarkerPrefix = "<!-- pushdalimits-request:";
}
