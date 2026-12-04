using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Core.Configuration;

public sealed record ProjectRegistration(
    string Id,
    string Name,
    string RepositoryPath,
    string ExchangeDirectory)
{
    public string? RemoteName { get; init; }

    public string? DefaultBranch { get; init; }

    public IReadOnlyList<string>? AllowedAgentActions { get; init; } = [];

    public IReadOnlyList<TestProfileRegistration>? TestProfiles { get; init; } = [];
}
