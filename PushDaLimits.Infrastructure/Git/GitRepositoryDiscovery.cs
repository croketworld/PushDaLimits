using PushDaLimits.Core.Git;

namespace PushDaLimits.Infrastructure.Git;

public sealed class GitRepositoryDiscovery : IRepositoryDiscovery
{
    public const int MaximumDepth = 20;
    public const int DefaultMaximumVisitedDirectories = 10_000;
    public const int DefaultMaximumRepositories = 250;

    private const int MaximumWarnings = 100;

    private static readonly HashSet<string> ExcludedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".nuget", "bin", "obj", "node_modules", "packages", "target", "vendor"
    };

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly GitCommandRunner _gitRunner;
    private readonly int _maximumVisitedDirectories;
    private readonly int _maximumRepositories;

    public GitRepositoryDiscovery(
        GitCommandRunner? gitRunner = null,
        int maximumVisitedDirectories = DefaultMaximumVisitedDirectories,
        int maximumRepositories = DefaultMaximumRepositories)
    {
        if (maximumVisitedDirectories is < 1 or > DefaultMaximumVisitedDirectories)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumVisitedDirectories));
        }

        if (maximumRepositories is < 1 or > DefaultMaximumRepositories)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRepositories));
        }

        _gitRunner = gitRunner ?? new GitCommandRunner(TimeSpan.FromSeconds(3));
        _maximumVisitedDirectories = maximumVisitedDirectories;
        _maximumRepositories = maximumRepositories;
    }

    public async Task<RepositoryDiscoveryResult> FindRepositoriesAsync(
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

        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();

        var warnings = new List<string>();
        var pending = new Queue<(string Path, int Depth)>();
        var repositories = new List<DiscoveredRepository>();
        var directoriesScheduled = 1;
        var directoriesVisited = 1;
        var isComplete = true;
        var isTruncated = false;

        DiscoveredRepository? rootRepository;
        try
        {
            rootRepository = await TryResolveRepositoryAsync(fullRoot, depth: 0, warnings, cancellationToken).ConfigureAwait(false);
        }
        catch (GitOperationException exception) when (exception.Kind == GitFailureKind.Timeout)
        {
            isComplete = false;
            AddWarning(warnings, $"Git validation timed out for repository candidate '{fullRoot}'.");
            rootRepository = null;
        }
        if (rootRepository is not null)
        {
            repositories.Add(rootRepository);
        }
        else
        {
            EnqueueChildDirectories(
                fullRoot,
                depth: 0,
                pending,
                ref directoriesScheduled,
                warnings,
                ref isComplete,
                ref isTruncated,
                cancellationToken);
        }

        while (pending.TryDequeue(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            directoriesVisited++;

            DiscoveredRepository? repository;
            try
            {
                repository = await TryResolveRepositoryAsync(current.Path, current.Depth, warnings, cancellationToken).ConfigureAwait(false);
            }
            catch (GitOperationException exception) when (exception.Kind == GitFailureKind.Timeout)
            {
                isComplete = false;
                AddWarning(warnings, $"Git validation timed out for repository candidate '{current.Path}'.");
                repository = null;
            }
            if (repository is not null)
            {
                if (repositories.Count >= _maximumRepositories)
                {
                    isComplete = false;
                    isTruncated = true;
                    AddWarning(warnings, $"The repository result limit of {_maximumRepositories} was reached; discovery stopped early.");
                    break;
                }

                repositories.Add(repository);
                continue;
            }

            if (current.Depth < maxDepth)
            {
                EnqueueChildDirectories(
                    current.Path,
                    current.Depth + 1,
                    pending,
                    ref directoriesScheduled,
                    warnings,
                    ref isComplete,
                    ref isTruncated,
                    cancellationToken);
            }

            if ((directoriesVisited & 255) == 0)
            {
                await Task.Yield();
            }
        }

        return new RepositoryDiscoveryResult(
            fullRoot,
            maxDepth,
            directoriesVisited,
            isComplete,
            isTruncated,
            repositories.OrderBy(repository => repository.Path, PathComparer).ToArray(),
            warnings.ToArray());
    }

    private async Task<DiscoveredRepository?> TryResolveRepositoryAsync(
        string path,
        int depth,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var gitPath = Path.Combine(path, ".git");
        var isWorktree = File.Exists(gitPath);
        if (!isWorktree && !Directory.Exists(gitPath))
        {
            return null;
        }

        var result = await _gitRunner.RunAsync(path, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            AddWarning(warnings, $"Skipped invalid Git marker at '{path}'.");
            return null;
        }

        if (result.StandardOutputTruncated)
        {
            AddWarning(warnings, $"Git returned a truncated repository root for '{path}'.");
            return null;
        }

        var resolvedRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(TrimLineEnding(result.StandardOutput)));
        if (!PathComparer.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), resolvedRoot))
        {
            AddWarning(warnings, $"Skipped Git marker at '{path}' because it resolves to a different working-tree root.");
            return null;
        }

        return new DiscoveredRepository(resolvedRoot, isWorktree, depth);
    }

    private void EnqueueChildDirectories(
        string parent,
        int depth,
        Queue<(string Path, int Depth)> pending,
        ref int directoriesScheduled,
        List<string> warnings,
        ref bool isComplete,
        ref bool isTruncated,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(parent, "*", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ExcludedDirectoryNames.Contains(Path.GetFileName(directory)))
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
                    isComplete = false;
                    AddWarning(warnings, $"Could not inspect directory '{directory}': {exception.Message}");
                    continue;
                }

                if (directoriesScheduled >= _maximumVisitedDirectories)
                {
                    isComplete = false;
                    isTruncated = true;
                    AddWarning(warnings, $"The directory scan budget of {_maximumVisitedDirectories} was reached; discovery stopped early.");
                    break;
                }

                pending.Enqueue((directory, depth));
                directoriesScheduled++;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            isComplete = false;
            AddWarning(warnings, $"Could not scan directory '{parent}': {exception.Message}");
        }
    }

    private static void AddWarning(List<string> warnings, string warning)
    {
        if (warnings.Count < MaximumWarnings - 1)
        {
            warnings.Add(warning);
        }
        else if (warnings.Count == MaximumWarnings - 1)
        {
            warnings.Add("Additional discovery warnings were omitted.");
        }
    }

    private static string TrimLineEnding(string value)
    {
        if (value.EndsWith("\r\n", StringComparison.Ordinal))
        {
            return value[..^2];
        }

        return value.EndsWith('\r', StringComparison.Ordinal)
            || value.EndsWith('\n', StringComparison.Ordinal)
            ? value[..^1]
            : value;
    }
}
