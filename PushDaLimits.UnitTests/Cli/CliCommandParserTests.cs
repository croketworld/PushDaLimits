using PushDaLimits.Cli;

namespace PushDaLimits.UnitTests.Cli;

public sealed class CliCommandParserTests
{
    [Fact]
    public void RejectsEmptyProjectIdsForShowAndRemove()
    {
        var parser = new CliCommandParser();

        Assert.False(parser.Parse(["project", "show", ""]).IsSuccess);
        Assert.False(parser.Parse(["project", "remove", ""]).IsSuccess);
    }
    [Fact]
    public void ParsesProjectAddOptions()
    {
        var result = new CliCommandParser().Parse([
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
    public void RejectsProjectAddWithoutRequiredOptions()
    {
        var result = new CliCommandParser().Parse(["project", "add", "--id", "alpha"]);

        Assert.False(result.IsSuccess);
        Assert.Contains("--name", result.Error);
        Assert.Contains("--repo", result.Error);
        Assert.Contains("--exchange-dir", result.Error);
    }

    [Fact]
    public void RejectsUnknownCommands()
    {
        var result = new CliCommandParser().Parse(["project", "publish"]);

        Assert.False(result.IsSuccess);
        Assert.Contains("Unknown project command", result.Error);
    }
}
