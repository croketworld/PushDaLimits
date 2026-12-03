namespace PushDaLimits.Core.Git;

public sealed record DiscoveredRepository(string Path, bool IsWorktree, int Depth);
