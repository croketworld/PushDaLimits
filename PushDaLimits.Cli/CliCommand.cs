namespace PushDaLimits.Cli;

internal sealed record CliCommand(
    CliCommandKind Kind,
    string? Id = null,
    string? Name = null,
    string? RepositoryPath = null,
    string? ExchangeDirectory = null,
    bool Json = false,
    string? RemoteName = null,
    int MaxDepth = 3,
    string? RequestId = null,
    string? AllowedAgentAction = null);
