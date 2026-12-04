using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Infrastructure.AgentExchange;

public sealed class FileAgentExchangeStore : IAgentExchangeStore, ITestRunStore
{
    private const int MaximumQueueFiles = 1_000;
    private const int MaximumReceiptBytes = 32 * 1024;
    private const string InboxName = "inbox";
    private const string ProcessingName = "processing";
    private const string DoneName = "done";
    private const string FailedName = "failed";
    private const string OutboxName = "outbox";
    private const string StateName = "state";
    private const string OperationsName = "operations";
    private const string TestsName = "tests";
    private const string LockFileName = ".pushdalimits.lock";

    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public IDisposable AcquireProjectLock(
        string exchangeDirectory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var layout = PrepareLayout(exchangeDirectory);
        var path = ContainedPath(layout.Root, LockFileName);
        RejectReparsePoint(path);

        try
        {
            return new FileProjectLock(path);
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException(
                "Another process is already working on this project's agent exchange directory.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException(
                "The project agent exchange directory is not writable.",
                exception);
        }
    }

    public async Task<AgentRequestClaim?> ClaimNextAsync(
        string exchangeDirectory,
        CancellationToken cancellationToken = default)
    {
        var layout = PrepareLayout(exchangeDirectory);
        var processingFiles = GetMarkdownFiles(layout.Processing, onlyGeneratedNames: true);
        if (processingFiles.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = processingFiles[0];
            return await ReadClaimAsync(Path.GetFileNameWithoutExtension(path), path, cancellationToken).ConfigureAwait(false);
        }

        var inboxFiles = GetMarkdownFiles(layout.Inbox, onlyGeneratedNames: false);
        foreach (var source in inboxFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var token = Guid.NewGuid().ToString("N");
            var destination = ContainedPath(layout.Processing, token + ".md");
            try
            {
                File.Move(source, destination);
                return await ReadClaimAsync(token, destination, cancellationToken).ConfigureAwait(false);
            }
            catch (FileNotFoundException)
            {
                // Another producer may remove a file before it is claimed.
            }
        }

        return null;
    }

    public Task<bool> HasPendingAsync(
        string exchangeDirectory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var layout = PrepareLayout(exchangeDirectory);
        var processing = GetMarkdownFiles(layout.Processing, onlyGeneratedNames: true);
        var inbox = GetMarkdownFiles(layout.Inbox, onlyGeneratedNames: false);
        return Task.FromResult(processing.Count > 0 || inbox.Count > 0);
    }

    public async Task<AgentRequestReceipt?> FindReceiptAsync(
        string exchangeDirectory,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        var layout = PrepareLayout(exchangeDirectory);
        var path = ReceiptPath(layout, requestId, ".json");
        if (!File.Exists(path))
        {
            return null;
        }

        RejectReparsePoint(path);
        try
        {
            var file = new FileInfo(path);
            if (file.Length > MaximumReceiptBytes)
            {
                throw new AgentExchangeStorageException("A stored agent request receipt exceeds the supported size limit.");
            }

            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<AgentRequestReceipt>(bytes, JsonOptions)
                ?? throw new AgentExchangeStorageException("A stored agent request receipt is empty.");
        }
        catch (JsonException exception)
        {
            throw new AgentExchangeStorageException("A stored agent request receipt is invalid JSON.", exception);
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException("Unable to read the stored agent request receipt.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException("Access to the stored agent request receipt was denied.", exception);
        }
    }

    public async Task WriteReceiptAsync(
        string exchangeDirectory,
        AgentRequestReceipt receipt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        var layout = PrepareLayout(exchangeDirectory);
        var key = receipt.RequestId ?? receipt.OperationId;
        var jsonPath = ReceiptPath(layout, key, ".json");
        var markdownPath = ReceiptPath(layout, key, ".md");
        var json = JsonSerializer.SerializeToUtf8Bytes(receipt, JsonOptions);
        var markdown = Utf8NoBom.GetBytes(AgentRequestReceiptSerializer.ToMarkdown(receipt));
        await WriteAtomicallyAsync(markdownPath, markdown, cancellationToken).ConfigureAwait(false);
        // The JSON file is the idempotency index. Publish it last so its presence guarantees
        // that the human- and agent-readable receipt projection was committed first.
        await WriteAtomicallyAsync(jsonPath, json, cancellationToken).ConfigureAwait(false);
    }

    public Task MoveToTerminalAsync(
        string exchangeDirectory,
        string token,
        bool succeeded,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (!IsToken(token))
        {
            throw new AgentExchangeStorageException("The request claim token is invalid.");
        }

        var layout = PrepareLayout(exchangeDirectory);
        var source = ContainedPath(layout.Processing, token + ".md");
        if (!TryGetAttributes(source, out _))
        {
            return Task.CompletedTask;
        }

        var destinationDirectory = succeeded ? layout.Done : layout.Failed;
        var destination = ContainedPath(destinationDirectory, token + ".md");
        try
        {
            File.Move(source, destination);
            return Task.CompletedTask;
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException("Unable to complete the agent request file transition.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException("Access to the agent request folders was denied.", exception);
        }
    }

    public async Task<(string MarkdownPath, string JsonPath)> WriteStateReportAsync(
        string exchangeDirectory,
        AgentStateReport report,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (!IsSafeProjectId(report.ProjectId))
        {
            throw new AgentExchangeStorageException("The state report project ID cannot be used as a file name.");
        }

        var layout = PrepareLayout(exchangeDirectory);
        var markdownRelativePath = $"{OutboxName}/{StateName}/{report.ProjectId}.md";
        var jsonRelativePath = $"{OutboxName}/{StateName}/{report.ProjectId}.json";
        var markdownPath = ContainedPath(layout.State, report.ProjectId + ".md");
        var jsonPath = ContainedPath(layout.State, report.ProjectId + ".json");
        var markdown = Utf8NoBom.GetBytes(AgentStateReportSerializer.ToMarkdown(report));
        var json = Utf8NoBom.GetBytes(AgentStateReportSerializer.ToJson(report));

        await WriteAtomicallyAsync(markdownPath, markdown, cancellationToken).ConfigureAwait(false);
        await WriteAtomicallyAsync(jsonPath, json, cancellationToken).ConfigureAwait(false);
        return (markdownRelativePath, jsonRelativePath);
    }

    public async Task<(string MarkdownPath, string JsonPath)> WriteAsync(
        string exchangeDirectory,
        TestRunRecord result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!IsSafeProjectId(result.ProfileId)
            || !IsValidSha(result.TestedHeadSha)
            || !IsToken(result.RunId))
        {
            throw new AgentExchangeStorageException("The test result contains an unsafe profile, commit, or run ID.");
        }

        var layout = PrepareLayout(exchangeDirectory);
        var profileDirectory = EnsureManagedDirectory(layout.Tests, result.ProfileId);
        var commitDirectory = EnsureManagedDirectory(profileDirectory, result.TestedHeadSha);
        var markdownPath = ContainedPath(commitDirectory, result.RunId + ".md");
        var jsonPath = ContainedPath(commitDirectory, result.RunId + ".json");
        var markdownRelativePath = $"outbox/{TestsName}/{result.ProfileId}/{result.TestedHeadSha}/{result.RunId}.md";
        var jsonRelativePath = $"outbox/{TestsName}/{result.ProfileId}/{result.TestedHeadSha}/{result.RunId}.json";
        var persistedResult = result with
        {
            MarkdownPath = markdownRelativePath,
            JsonPath = jsonRelativePath
        };
        var markdown = Utf8NoBom.GetBytes(TestRunReportSerializer.ToMarkdown(persistedResult));
        var json = Utf8NoBom.GetBytes(TestRunReportSerializer.ToJson(persistedResult));

        await WriteAtomicallyAsync(markdownPath, markdown, cancellationToken).ConfigureAwait(false);
        await WriteAtomicallyAsync(jsonPath, json, cancellationToken).ConfigureAwait(false);
        return (markdownRelativePath, jsonRelativePath);
    }

    private static async Task<AgentRequestClaim> ReadClaimAsync(
        string token,
        string path,
        CancellationToken cancellationToken)
    {
        if (!IsToken(token))
        {
            throw new AgentExchangeStorageException("The request claim token is invalid.");
        }

        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                return new AgentRequestClaim(
                    token,
                    null,
                    "request.file.symlink",
                    "Reparse-point request files are not allowed.");
            }

            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (stream.ConfigureAwait(false))
            {
                if (stream.Length > AgentExchangeContract.MaximumRequestBytes)
                {
                    return new AgentRequestClaim(
                        token,
                        null,
                        "request.size.exceeded",
                        $"Request files cannot exceed {AgentExchangeContract.MaximumRequestBytes} bytes.");
                }

                var payload = new byte[checked((int)stream.Length)];
                await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
                return new AgentRequestClaim(token, payload);
            }
        }
        catch (FileNotFoundException)
        {
            return new AgentRequestClaim(token, null, "request.file.missing", "The request file is no longer available.");
        }
        catch (IOException)
        {
            return new AgentRequestClaim(token, null, "request.file.read_failed", "The request file could not be read.");
        }
        catch (UnauthorizedAccessException)
        {
            return new AgentRequestClaim(token, null, "request.file.read_failed", "The request file could not be read.");
        }
    }

    private static async Task WriteAtomicallyAsync(
        string destinationPath,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(destinationPath)
            ?? throw new AgentExchangeStorageException("The agent exchange output path has no parent directory.");
        var temporaryPath = ContainedPath(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException("Unable to write agent exchange data atomically.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException("The agent exchange output directory is not writable.", exception);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (IOException)
            {
                // Do not hide the original write error with temporary-file cleanup.
            }
            catch (UnauthorizedAccessException)
            {
                // Do not hide the original write error with temporary-file cleanup.
            }
        }
    }

    private static ExchangeLayout PrepareLayout(string exchangeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchangeDirectory);
        if (!Path.IsPathFullyQualified(exchangeDirectory))
        {
            throw new AgentExchangeStorageException("The configured exchange directory must be an absolute path.");
        }

        string root;
        try
        {
            root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(exchangeDirectory));
            if (!Directory.Exists(root))
            {
                throw new AgentExchangeStorageException("The configured exchange directory does not exist.");
            }

            RejectReparsePoint(root);
        }
        catch (AgentExchangeStorageException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new AgentExchangeStorageException("The configured exchange directory is not accessible.", exception);
        }

        var inbox = EnsureManagedDirectory(root, InboxName);
        var processing = EnsureManagedDirectory(root, ProcessingName);
        var done = EnsureManagedDirectory(root, DoneName);
        var failed = EnsureManagedDirectory(root, FailedName);
        var outbox = EnsureManagedDirectory(root, OutboxName);
        var state = EnsureManagedDirectory(outbox, StateName);
        var operations = EnsureManagedDirectory(outbox, OperationsName);
        var tests = EnsureManagedDirectory(outbox, TestsName);
        return new ExchangeLayout(root, inbox, processing, done, failed, state, operations, tests);
    }

    private static string EnsureManagedDirectory(string parent, string name)
    {
        var path = ContainedPath(parent, name);
        if (File.Exists(path))
        {
            throw new AgentExchangeStorageException("An agent exchange directory path is occupied by a file.");
        }

        try
        {
            Directory.CreateDirectory(path);
            RejectReparsePoint(path);
            return path;
        }
        catch (AgentExchangeStorageException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentExchangeStorageException("Unable to prepare the agent exchange folders.", exception);
        }
    }

    private static List<string> GetMarkdownFiles(string directory, bool onlyGeneratedNames)
    {
        try
        {
            var files = Directory.EnumerateFiles(directory, "*.md", SearchOption.TopDirectoryOnly)
                .Take(MaximumQueueFiles + 1)
                .ToArray();
            if (files.Length > MaximumQueueFiles)
            {
                throw new AgentExchangeStorageException($"The agent exchange queue exceeds {MaximumQueueFiles} files.");
            }

            return files
                .Where(path => !onlyGeneratedNames || IsToken(Path.GetFileNameWithoutExtension(path)))
                .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                .ToList();
        }
        catch (AgentExchangeStorageException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentExchangeStorageException("Unable to inspect the agent request queue.", exception);
        }
    }

    private static string ReceiptPath(ExchangeLayout layout, string key, string extension)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Utf8NoBom.GetBytes(key)));
        return ContainedPath(layout.Operations, digest + extension);
    }

    private static string ContainedPath(string parent, string child)
    {
        var fullParent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        var fullPath = Path.GetFullPath(Path.Combine(fullParent, child));
        var prefix = fullParent + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(prefix, PathComparison))
        {
            throw new AgentExchangeStorageException("An agent exchange path escaped its configured directory.");
        }

        return fullPath;
    }

    private static void RejectReparsePoint(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new AgentExchangeStorageException("Agent exchange paths cannot be reparse points.");
            }
        }
        catch (FileNotFoundException)
        {
            // A missing file is handled by its caller; missing managed directories are created first.
        }
        catch (DirectoryNotFoundException)
        {
            // A missing file is handled by its caller; missing managed directories are created first.
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException("Unable to inspect an agent exchange path.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException("Access to an agent exchange path was denied.", exception);
        }
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            attributes = default;
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            attributes = default;
            return false;
        }
        catch (IOException exception)
        {
            throw new AgentExchangeStorageException("Unable to inspect a claimed request file.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new AgentExchangeStorageException("Access to a claimed request file was denied.", exception);
        }
    }

    private static bool IsToken(string value) =>
        value.Length == 32 && Guid.TryParseExact(value, "N", out _);

    private static bool IsSafeProjectId(string value) =>
        value.Length is >= 1 and <= 63
        && (char.IsAsciiLetterLower(value[0]) || char.IsAsciiDigit(value[0]))
        && value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

    private static bool IsValidSha(string value) =>
        value.Length is 40 or 64 && value.All(Uri.IsHexDigit);

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }

    private sealed record ExchangeLayout(
        string Root,
        string Inbox,
        string Processing,
        string Done,
        string Failed,
        string State,
        string Operations,
        string Tests);

    private sealed class FileProjectLock : IDisposable
    {
        private readonly FileStream _stream;

        public FileProjectLock(string path)
        {
            _stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        public void Dispose() => _stream.Dispose();
    }
}
