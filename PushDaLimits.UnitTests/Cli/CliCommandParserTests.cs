using PushDaLimits.Cli;

namespace PushDaLimits.UnitTests.Cli;

public sealed class CliCommandParserTests
{
    [Fact]
    public void RejectsEmptyProjectIdsForShowAndRemove()
    {

        Assert.False(CliCommandParser.Parse(["project", "show", ""]).IsSuccess);
        Assert.False(CliCommandParser.Parse(["project", "remove", ""]).IsSuccess);
    }
    [Fact]
    public void ParsesProjectAddOptions()
    {
        var result = CliCommandParser.Parse([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha Project",
            "--repo", @"C:\work\alpha",
            "--exchange-dir", @"C:\work\alpha-agent"
        ]);

        Assert.True(result.IsSuccess);
        Assert.Equal(CliCommandKind.ProjectAdd, result.Command!.Kind);
        Assert.Equal("alpha", result.Command.Id);
        Assert.Equal("Alpha Project", result.Command.Name);
        Assert.Equal(@"C:\work\alpha", result.Command.RepositoryPath);
        Assert.Equal(@"C:\work\alpha-agent", result.Command.ExchangeDirectory);
    }

    [Fact]
    public void ParsesExplicitAgentActionAllowlistEntryOnProjectRegistration()
    {
        var result = CliCommandParser.Parse([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha Project",
            "--repo", @"C:\work\alpha",
            "--exchange-dir", @"C:\work\alpha-agent",
            "--allow-agent-action", "refresh-state"
        ]);

        Assert.True(result.IsSuccess);
        Assert.Equal("refresh-state", result.Command!.AllowedAgentAction);
    }

    [Fact]
    public void RejectsProjectAddWithoutRequiredOptions()
    {
        var result = CliCommandParser.Parse(["project", "add", "--id", "alpha"]);

        Assert.False(result.IsSuccess);
        Assert.Contains("--name", result.Error, StringComparison.Ordinal);
        Assert.Contains("--repo", result.Error, StringComparison.Ordinal);
        Assert.Contains("--exchange-dir", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsUnknownCommands()
    {
        var result = CliCommandParser.Parse(["project", "publish"]);

        Assert.False(result.IsSuccess);
        Assert.Contains("Unknown project command", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sync", "ProjectSync")]
    [InlineData("process-requests", "ProjectProcessRequests")]
    public void ParsesProjectAgentExchangeCommands(string commandName, string expectedKind)
    {
        var result = CliCommandParser.Parse(["project", commandName, "alpha", "--json"]);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedKind, result.Command!.Kind.ToString());
        Assert.Equal("alpha", result.Command.Id);
        Assert.True(result.Command.Json);
    }

    [Fact]
    public void ParsesProjectRequestStatusArguments()
    {
        var result = CliCommandParser.Parse(["project", "request-status", "alpha", "request-1", "--json"]);

        Assert.True(result.IsSuccess);
        Assert.Equal(CliCommandKind.ProjectRequestStatus, result.Command!.Kind);
        Assert.Equal("alpha", result.Command.Id);
        Assert.Equal("request-1", result.Command.RequestId);
        Assert.True(result.Command.Json);
    }

    [Fact]
    public void RejectsRequestStatusWithoutRequestId()
    {
        var result = CliCommandParser.Parse(["project", "request-status", "alpha"]);

        Assert.False(result.IsSuccess);
        Assert.Contains("request-status", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ParsesProfileDefinitionWithRepeatedArgumentsAndEnvironmentAllowlist()
    {
        var result = CliCommandParser.Parse([
            "project", "profile", "add", "alpha",
            "--id", "fast-tests",
            "--executable", "dotnet",
            "--working-directory", ".",
            "--timeout-seconds", "300",
            "--max-output-chars", "8192",
            "--arg", "test project.sln",
            "--arg", "--filter",
            "--arg", "FullyQualifiedName~A Test",
            "--env", "PATH",
            "--env", "DOTNET_ROOT",
            "--allow-request",
            "--json"]);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(CliCommandKind.ProjectProfileAdd, result.Command!.Kind);
        Assert.Equal("alpha", result.Command.Id);
        Assert.Equal("fast-tests", result.Command.ProfileId);
        Assert.Equal("dotnet", result.Command.Executable);
        Assert.Equal(["test project.sln", "--filter", "FullyQualifiedName~A Test"], result.Command.ProfileArguments);
        Assert.Equal(["PATH", "DOTNET_ROOT"], result.Command.AllowedEnvironmentVariables);
        Assert.Equal(8_192, result.Command.MaximumOutputCharacters);
        Assert.True(result.Command.AllowAgentRequest);
        Assert.True(result.Command.Json);
    }

    [Fact]
    public void ParsesProjectTestAndProfileListingCommands()
    {
        var test = CliCommandParser.Parse(["project", "test", "alpha", "fast-tests", "--json"]);
        var list = CliCommandParser.Parse(["project", "profile", "list", "alpha"]);

        Assert.True(test.IsSuccess, test.Error);
        Assert.Equal(CliCommandKind.ProjectTest, test.Command!.Kind);
        Assert.Equal("fast-tests", test.Command.ProfileId);
        Assert.True(test.Command.Json);
        Assert.True(list.IsSuccess, list.Error);
        Assert.Equal(CliCommandKind.ProjectProfileList, list.Command!.Kind);
    }

    [Fact]
    public void RejectsDuplicateSingleValueOptionsAndOutOfRangeTimeouts()
    {
        var duplicate = CliCommandParser.Parse([
            "project", "profile", "add", "alpha",
            "--id", "one", "--id", "two",
            "--executable", "dotnet", "--working-directory", ".", "--timeout-seconds", "30"]);
        var timeout = CliCommandParser.Parse([
            "project", "profile", "add", "alpha",
            "--id", "one", "--executable", "dotnet", "--working-directory", ".", "--timeout-seconds", "0"]);

        Assert.False(duplicate.IsSuccess);
        Assert.Contains("more than once", duplicate.Error, StringComparison.Ordinal);
        Assert.False(timeout.IsSuccess);
        Assert.Contains("between 1 and", timeout.Error, StringComparison.Ordinal);
    }
}
