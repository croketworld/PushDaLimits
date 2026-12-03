using PushDaLimits.Core.Git;

namespace PushDaLimits.Infrastructure.Git;

public sealed class GitRepositoryDiscovery : IRepositoryDiscovery
{
    public const int MaximumDepth = 20;

    private static readonly HashSet<string> ExcludedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".nuget", "bin", "obj", "node_modules", "packages", "target", "vendor"
    };

    public Task<IReadOnlyList<DiscoveredRepository>> FindRepositoriesAsync(
        string root,
        int maxDepth,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (!Path.IsPathFullyQualified(root))
        {
            throw new ArgumentException("The discovery root must be an absolute path.", nameof(root));
        }

        if (maxDepth < 0 || maxDepth > MaximumDepth)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDepth),
                $"Discovery depth must be between 0 and {MaximumDepth}.");
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(fullRoot))
        {
            throw new ArgumentException($"Discovery root does not exist: {fullRoot}", nameof(root));
        }

        var results = new List<DiscoveredRepository>();
        var pending = new Queue<(string Path, int Depth)>();
        if (IsRepository(fullRoot, out var rootIsWorktree))
        {
            results.Add(new DiscoveredRepository(fullRoot, rootIsWorktree, 0));
        }
        else
        {
            EnqueueChildDirectories(fullRoot, 0, pending);
        }

        while (pending.TryDequeue(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsRepository(current.Path, out var isWorktree))
            {
                results.Add(new DiscoveredRepository(current.Path, isWorktree, current.Depth));
                continue;
            }

            if (current.Depth >= maxDepth)
            {
                continue;
            }

            EnqueueChildDirectories(current.Path, current.Depth + 1, pending);
        }

        IReadOnlyList<DiscoveredRepository> ordered = results
            .OrderBy(result => result.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Task.FromResult(ordered);
    }

    private static bool IsRepository(string path, out bool isWorktree)
    {
        var gitPath = Path.Combine(path, ".git");
        isWorktree = File.Exists(gitPath);
        return isWorktree || Directory.Exists(gitPath);
    }

    private static void EnqueueChildDirectories(
        string parent,
        int depth,
        Queue<(string Path, int Depth)> pending)
    {
        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(parent, "*", SearchOption.TopDirectoryOnly)
                .OrderBy(directory => directory, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var directory in directories)
        {
            var name = Path.GetFileName(directory);
            if (ExcludedDirectoryNames.Contains(name))
            {
                continue;
            }

            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            pending.Enqueue((directory, depth));
        }
    }
}
