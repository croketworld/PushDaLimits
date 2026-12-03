using System.Text.Json;
using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.UnitTests.Helpers;

namespace PushDaLimits.UnitTests.Cli;

public sealed class CliApplicationTests
{
    [Fact]
    public async Task RedirectedStdinWithoutCommandReturnsUsageErrorWithoutPrompting()
    {
        var input = new ThrowOnReadTextReader();
        var output = new StringWriter();
        var error = new StringWriter();
        var registry = new ProjectRegistry(new InMemoryAppConfigurationStore(), new AppConfigurationValidator());
        var application = new CliApplication(registry, input, output, error);

        var exitCode = await application.RunAsync([], inputIsRedirected: true, TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Contains("command", error.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task ConfigAndProjectCommandsWorkWithoutPrompts()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repo");
        var exchange = temp.CreateDirectory("exchange");
        var application = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(0, await application.RunAsync(["config", "init"], true, cancellationToken));
        Assert.Contains("configuration is ready", output.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(error.ToString());

        Assert.Equal(0, await application.RunAsync([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha",
            "--repo", repository,
            "--exchange-dir", exchange
        ], true, cancellationToken));

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "list", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString());
        Assert.Contains("repositoryPath", output.ToString());

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "ALPHA"], true, cancellationToken));
        Assert.Contains("Agent exchange:", output.ToString());
        Assert.Contains(exchange, output.ToString());

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "alpha", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString());

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "alpha", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString());

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "remove", "alpha"], true, cancellationToken));
        Assert.True(Directory.Exists(repository));
        Assert.True(Directory.Exists(exchange));
        Assert.Contains("left untouched", output.ToString());

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "list"], true, cancellationToken));
        Assert.Contains("No projects are registered", output.ToString());
    }

    [Fact]
    public async Task MenuUsesRegistryAndReturnsOnExitSelection()
    {
        using var temp = new TemporaryDirectory();
        var input = new StringReader("1" + Environment.NewLine + "0" + Environment.NewLine);
        var application = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            input,
            out var output,
            out var error);

        var exitCode = await application.RunAsync([], inputIsRedirected: false, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("PushDaLimits", output.ToString());
        Assert.Contains("No projects are registered", output.ToString());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task InvalidProjectPathsMapToConfigurationExitCode()
    {
        using var temp = new TemporaryDirectory();
        var exchange = temp.CreateDirectory("exchange");
        var application = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out _,
            out var error);

        var exitCode = await application.RunAsync([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha",
            "--repo", System.IO.Path.Combine(temp.Path, "missing-repo"),
            "--exchange-dir", exchange
        ], true, TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Contains("does not exist", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnsupportedConfigurationVersionMapsToStableConfigurationExitCode()
    {
        using var temp = new TemporaryDirectory();
        var configurationPath = System.IO.Path.Combine(temp.Path, "config.json");
        var store = new JsonAppConfigurationStore(configurationPath);
        await store.SaveAsync(
            new AppConfiguration { SchemaVersion = 99 },
            TestContext.Current.CancellationToken);

        var application = CreateApplication(configurationPath, new StringReader(string.Empty), out var output, out var error);
        var exitCode = await application.RunAsync(
            ["project", "list", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Empty(error.ToString());
        using var document = JsonDocument.Parse(output.ToString());
        var errorElement = document.RootElement.GetProperty("error");
        Assert.Equal("configuration.invalid", errorElement.GetProperty("code").GetString());
        Assert.Equal(
            "configuration.version.unsupported",
            errorElement.GetProperty("issues")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task JsonShowReturnsStructuredNotFoundError()
    {
        using var temp = new TemporaryDirectory();
        var application = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);

        var exitCode = await application.RunAsync(
            ["project", "show", "missing", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Empty(error.ToString());
        using var document = JsonDocument.Parse(output.ToString());
        Assert.Equal(
            "project.not_found",
            document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }
    private static CliApplication CreateApplication(
        string configurationPath,
        TextReader input,
        out StringWriter output,
        out StringWriter error)
    {
        output = new StringWriter();
        error = new StringWriter();
        var store = new JsonAppConfigurationStore(configurationPath);
        var registry = new ProjectRegistry(store, new AppConfigurationValidator());
        return new CliApplication(registry, input, output, error);
    }

    private sealed class ThrowOnReadTextReader : StringReader
    {
        public ThrowOnReadTextReader() : base(string.Empty) { }

        public override string? ReadLine()
        {
            throw new InvalidOperationException("The scripted CLI tried to read from stdin.");
        }
    }

    private sealed class InMemoryAppConfigurationStore : IAppConfigurationStore
    {
        public Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new AppConfiguration());
        }

        public Task SaveAsync(AppConfiguration configuration, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }
    }
}
