using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Infrastructure.TestProfiles;

public sealed class ProcessTestProfileRunner(TimeProvider? timeProvider = null) : ITestProfileRunner
{
    private const int ReadBufferSize = 4_096;
    private const string RedactionMarker = "[REDACTED]";
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<TestProfileExecution> RunAsync(
        TestProfileRegistration profile,
        string workingDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        var startedAt = _timeProvider.GetUtcNow();
        var startTimestamp = _timeProvider.GetTimestamp();
        var secrets = new List<string>();
        using var process = new Process();

        try
        {
            var startInfo = CreateStartInfo(profile, workingDirectory, secrets);
            process.StartInfo = startInfo;
            if (!process.Start())
            {
                return CreateFailedStart(startedAt, startTimestamp);
            }
        }
        catch (Exception exception) when (IsStartFailure(exception))
        {
            return CreateFailedStart(startedAt, startTimestamp);
        }

        process.StandardInput.Close();
        var outputTask = CaptureAsync(process.StandardOutput, profile.MaximumOutputCharacters);
        var errorTask = CaptureAsync(process.StandardError, profile.MaximumOutputCharacters);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(profile.TimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        var timedOut = false;
        var cancelled = false;
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            await StopProcessAsync(process).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            cancelled = true;
            await StopProcessAsync(process).ConfigureAwait(false);
        }

        var captures = await Task.WhenAll(outputTask, errorTask).ConfigureAwait(false);
        var stdout = Redact(captures[0].Text, secrets, captures[0].Truncated, profile.MaximumOutputCharacters, out var stdoutTruncated);
        var stderr = Redact(captures[1].Text, secrets, captures[1].Truncated, profile.MaximumOutputCharacters, out var stderrTruncated);
        var completedAt = _timeProvider.GetUtcNow();
        var outcome = timedOut
            ? TestProfileOutcome.TimedOut
            : cancelled
                ? TestProfileOutcome.Cancelled
                : process.ExitCode == 0 ? TestProfileOutcome.Passed : TestProfileOutcome.Failed;
        var errorCode = timedOut ? "test.timeout" : cancelled ? "operation.cancelled" : null;
        var errorMessage = timedOut
            ? "The configured test profile exceeded its time limit and was terminated."
            : cancelled ? "The test profile was cancelled and its process was terminated." : null;

        return new TestProfileExecution(
            startedAt,
            completedAt,
            GetDurationMilliseconds(startTimestamp),
            timedOut || cancelled ? null : process.ExitCode,
            outcome,
            stdout,
            stderr,
            stdoutTruncated || stderrTruncated,
            errorCode,
            errorMessage);
    }

    private static ProcessStartInfo CreateStartInfo(
        TestProfileRegistration profile,
        string workingDirectory,
        List<string> secrets)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = profile.Executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in profile.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment.Clear();
        foreach (var name in profile.AllowedEnvironmentVariables)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (value is not null)
            {
                startInfo.Environment[name] = value;
                if (value.Length > 0)
                {
                    secrets.Add(value);
                }
            }
        }

        return startInfo;
    }

    private static async Task<OutputCapture> CaptureAsync(StreamReader reader, int maximumCharacters)
    {
        var buffer = new char[ReadBufferSize];
        var builder = new StringBuilder(Math.Min(ReadBufferSize, maximumCharacters));
        var truncated = false;
        int read;
        while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            var remaining = maximumCharacters - builder.Length;
            var captured = Math.Min(remaining, read);
            if (captured > 0)
            {
                builder.Append(buffer, 0, captured);
            }

            truncated |= captured < read;
        }

        return new OutputCapture(builder.ToString(), truncated);
    }

    private static string Redact(
        string value,
        IReadOnlyList<string> secrets,
        bool truncated,
        int maximumCharacters,
        out bool outputTruncated)
    {
        var result = value;
        foreach (var secret in secrets.OrderByDescending(secret => secret.Length))
        {
            result = result.Replace(secret, RedactionMarker, StringComparison.Ordinal);
        }

        if (truncated)
        {
            result = RemovePartialSecretSuffix(result, secrets);
        }

        outputTruncated = truncated || result.Length > maximumCharacters;
        if (result.Length > maximumCharacters)
        {
            result = result[..maximumCharacters];
            result = RemovePartialSecretSuffix(result, secrets);
        }

        return result;
    }

    private static string RemovePartialSecretSuffix(string value, IReadOnlyList<string> secrets)
    {
        var overlap = secrets
            .Where(secret => secret.Length > 1)
            .Select(secret => Math.Min(secret.Length - 1, value.Length))
            .SelectMany(maximum => Enumerable.Range(1, maximum).Reverse())
            .FirstOrDefault(length => secrets.Any(secret =>
                secret.Length > length
                && value.AsSpan(value.Length - length).SequenceEqual(secret.AsSpan(0, length))));
        return overlap == 0 ? value : value[..^overlap] + RedactionMarker;
    }

    private static async Task StopProcessAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process may exit between cancellation and the kill request.
        }

        try
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Process startup may have completed while cancellation was observed.
        }
    }

    private TestProfileExecution CreateFailedStart(DateTimeOffset startedAt, long startTimestamp) =>
        new(
            startedAt,
            _timeProvider.GetUtcNow(),
            GetDurationMilliseconds(startTimestamp),
            null,
            TestProfileOutcome.StartFailed,
            string.Empty,
            string.Empty,
            false,
            "test.start_failed",
            "The configured test executable could not be started.");

    private long GetDurationMilliseconds(long startTimestamp) =>
        (long)_timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;

    private static bool IsStartFailure(Exception exception) =>
        exception is Win32Exception or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException;

    private sealed record OutputCapture(string Text, bool Truncated);
}
