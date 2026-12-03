using System.Diagnostics;

namespace PushDaLimits.UnitTests.Helpers;

internal sealed class GitTestRepository : IDisposable
{
    private readonly TemporaryDirectory _workspace;

    public GitTestRepository()
    {
        _workspace = new TemporaryDirectory();
        WorkspaceRoot = _workspace.Path;
        Root = _workspace.CreateDirectory("repository");
        RunAt(WorkspaceRoot, "init", "--initial-branch=main", Root);
        ConfigureIdentity(Root);
    }

    public string WorkspaceRoot { get; }

    public string Root { get; }

    public string CreateFile(string relativePath, string contents)
    {
        var path = System.IO.Path.Combine(Root, relativePath);
        var directory = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, contents);
        return path;
    }

    public string Commit(string message)
    {
        RunAt(Root, "add", "--all");
        RunAt(Root, "commit", "-m", message);
        return RunAt(Root, "rev-parse", "HEAD").Trim();
    }

    public void ConfigureUpstream(string trackingCommit, string remote = "origin", string branch = "main")
    {
        RunAt(Root, "config", $"branch.{branch}.remote", remote);
        RunAt(Root, "config", $"branch.{branch}.merge", $"refs/heads/{branch}");
        SetTrackingReference(trackingCommit, remote, branch);
    }

    public void SetTrackingReference(string commit, string remote = "origin", string branch = "main")
    {
        RunAt(Root, "update-ref", $"refs/remotes/{remote}/{branch}", commit);
    }

    public string CreateBareRemote(string name = "origin")
    {
        var path = System.IO.Path.Combine(WorkspaceRoot, name + ".git");
        RunAt(WorkspaceRoot, "init", "--bare", "--initial-branch=main", path);
        RunAt(Root, "remote", "add", name, path);
        return path;
    }

    public string CloneBareRemote(string remotePath, string directoryName)
    {
        var path = System.IO.Path.Combine(WorkspaceRoot, directoryName);
        RunAt(WorkspaceRoot, "clone", remotePath, path);
        ConfigureIdentity(path);
        return path;
    }

    public static string RunAt(string workingDirectory, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start Git for a test repository.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var output = outputTask.GetAwaiter().GetResult();
        var error = errorTask.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Git test setup failed with exit code {process.ExitCode}: {error}{output}");
        }

        return output;
    }

    private static void ConfigureIdentity(string workingDirectory)
    {
        RunAt(workingDirectory, "config", "user.name", "PushDaLimits Tests");
        RunAt(workingDirectory, "config", "user.email", "pushdalimits-tests@example.invalid");
    }

    public void Dispose()
    {
        _workspace.Dispose();
    }
}
