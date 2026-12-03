using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using PushDaLimits.Core.Git;

namespace PushDaLimits.Infrastructure.Git;

public sealed class GitCommandRunner
{
    public const int DefaultMaximumStandardOutputCharacters = 4_000_000;
    public const int DefaultMaximumStandardErrorCharacters = 64_000;

    private readonly TimeSpan _timeout;
    private readonly int _maximumStandardOutputCharacters;
    private readonly int _maximumStandardErrorCharacters;

    public GitCommandRunner(
        TimeSpan? timeout = null,
        int maximumStandardOutputCharacters = DefaultMaximumStandardOutputCharacters,
        int maximumStandardErrorCharacters = DefaultMaximumStandardErrorCharacters)
    {
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
        if (_timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Git command timeout must be positive.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumStandardOutputCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumStandardErrorCharacters);

        _maximumStandardOutputCharacters = maximumStandardOutputCharacters;
        _maximumStandardErrorCharacters = maximumStandardErrorCharacters;
    }

    public async Task<GitCommandResult> RunAsync(
        string workingDirectory,
        IList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["GIT_OPTIONAL_LOCKS"] = "0";

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new GitOperationException(GitFailureKind.GitNotInstalled, "Unable to start Git.");
            }
        }
        catch (Win32Exception exception)
        {
            throw new GitOperationException(
                GitFailureKind.GitNotInstalled,
                "Git could not be started. Install Git and make sure it is available on PATH.",
                exception);
        }

        var standardOutputTask = ReadBoundedAsync(
            process.StandardOutput,
            _maximumStandardOutputCharacters,
            cancellationToken);
        var standardErrorTask = ReadBoundedAsync(
            process.StandardError,
            _maximumStandardErrorCharacters,
            cancellationToken);
        using var timeoutSource = new CancellationTokenSource(_timeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Kill(process);
            await DrainAsync(standardOutputTask, standardErrorTask).ConfigureAwait(false);
            throw new GitOperationException(
                GitFailureKind.Timeout,
                $"Git did not finish within {_timeout.TotalSeconds:0.#} seconds.");
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await DrainAsync(standardOutputTask, standardErrorTask).ConfigureAwait(false);
            throw;
        }

        var standardOutput = await standardOutputTask.ConfigureAwait(false);
        var standardError = await standardErrorTask.ConfigureAwait(false);
        return new GitCommandResult(
            process.ExitCode,
            standardOutput.Text,
            standardError.Text,
            standardOutput.Truncated,
            standardError.Truncated);
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited between the check and Kill.
        }
        catch (Win32Exception)
        {
            // The process may already have exited or may no longer be accessible.
        }
    }

    private static async Task<BoundedText> ReadBoundedAsync(
        StreamReader reader,
        int maximumCharacters,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder(Math.Min(maximumCharacters, 8192));
        var buffer = new char[8192];
        var truncated = false;
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            var available = maximumCharacters - builder.Length;
            if (available > 0)
            {
                var accepted = Math.Min(available, read);
                builder.Append(buffer, 0, accepted);
                truncated |= accepted < read;
            }
            else
            {
                truncated = true;
            }
        }

        return new BoundedText(builder.ToString(), truncated);
    }

    private static async Task DrainAsync(Task<BoundedText> standardOutputTask, Task<BoundedText> standardErrorTask)
    {
        try
        {
            await Task.WhenAll(standardOutputTask, standardErrorTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Output reads used the caller token; process termination is the primary outcome.
        }
        catch (IOException)
        {
            // Closing a pipe while the process tree is terminated is expected.
        }
    }

    private sealed record BoundedText(string Text, bool Truncated);
}
