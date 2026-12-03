using System.Text.Json;
using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;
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
        using var registry = new ProjectRegistry(new InMemoryAppConfigurationStore());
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
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);
        var application = fixture.Application;
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(0, await application.RunAsync(["config", "init"], true, cancellationToken));
        Assert.Contains("configuration is ready", output.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(error.ToString());

        Assert.Equal(0, await application.RunAsync([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha",
            "--repo", repository,
            "--exchange-dir", exchange,
            "--allow-agent-action", "refresh-state"
        ], true, cancellationToken));

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "list", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("repositoryPath", output.ToString(), StringComparison.Ordinal);

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "ALPHA"], true, cancellationToken));
        Assert.Contains("Agent exchange:", output.ToString(), StringComparison.Ordinal);
        Assert.Contains(exchange, output.ToString(), StringComparison.Ordinal);

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "alpha", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString(), StringComparison.Ordinal);
        using (var projectJson = JsonDocument.Parse(output.ToString()))
        {
            Assert.Equal(
                "refresh-state",
                projectJson.RootElement.GetProperty("allowedAgentActions")[0].GetString());
        }

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "show", "alpha", "--json"], true, cancellationToken));
        Assert.Contains(@"""id"": ""alpha""", output.ToString(), StringComparison.Ordinal);

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "remove", "alpha"], true, cancellationToken));
        Assert.True(Directory.Exists(repository));
        Assert.True(Directory.Exists(exchange));
        Assert.Contains("left untouched", output.ToString(), StringComparison.Ordinal);

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await application.RunAsync(["project", "list"], true, cancellationToken));
        Assert.Contains("No projects are registered", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MenuUsesRegistryAndReturnsOnExitSelection()
    {
        using var temp = new TemporaryDirectory();
        var input = new StringReader("1" + Environment.NewLine + "0" + Environment.NewLine);
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            input,
            out var output,
            out var error);
        var application = fixture.Application;

        var exitCode = await application.RunAsync([], inputIsRedirected: false, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("PushDaLimits", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("No projects are registered", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task MenuDiscoveryUsesDefaultDepthWhenInputIsBlank()
    {
        using var temp = new TemporaryDirectory();
        var input = new StringReader($"6{Environment.NewLine}{temp.Path}{Environment.NewLine}{Environment.NewLine}0{Environment.NewLine}");
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            input,
            out var output,
            out var error,
            new GitRepositoryDiscovery());

        var exitCode = await fixture.Application.RunAsync([], inputIsRedirected: false, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("maximum depth 3", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task InvalidProjectPathsMapToConfigurationExitCode()
    {
        using var temp = new TemporaryDirectory();
        var exchange = temp.CreateDirectory("exchange");
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out _,
            out var error);
        var application = fixture.Application;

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
    public async Task HumanProjectOutputEscapesControlCharacters()
    {
        using var temp = new TemporaryDirectory();
        var repository = temp.CreateDirectory("repository");
        var exchange = temp.CreateDirectory("exchange");
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(0, await fixture.Application.RunAsync([
            "project", "add",
            "--id", "alpha",
            "--name", "Alpha\nInjected",
            "--repo", repository,
            "--exchange-dir", exchange
        ], inputIsRedirected: true, cancellationToken));

        output.GetStringBuilder().Clear();
        Assert.Equal(0, await fixture.Application.RunAsync(["project", "list"], inputIsRedirected: true, cancellationToken));
        Assert.Contains("Alpha\\nInjected", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Alpha\nInjected", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task HumanProjectNotFoundErrorsEscapeControlCharacters()
    {
        using var temp = new TemporaryDirectory();
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);
        var id = "bad\u001B[31m";
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(2, await fixture.Application.RunAsync(["project", "show", id], true, cancellationToken));

        Assert.Contains("bad\\u001B[31m' is not registered", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', error.ToString());
        Assert.Empty(output.ToString());

        error.GetStringBuilder().Clear();
        Assert.Equal(2, await fixture.Application.RunAsync(["project", "remove", id], true, cancellationToken));

        Assert.Contains("bad\\u001B[31m' is not registered", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', error.ToString());
        Assert.Empty(output.ToString());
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

        using var fixture = CreateApplication(configurationPath, new StringReader(string.Empty), out var output, out var error);
        var application = fixture.Application;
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
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);
        var application = fixture.Application;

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

    [Fact]
    public async Task InvalidJsonCommandReturnsOnlyStructuredError()
    {
        using var temp = new TemporaryDirectory();
        using var fixture = CreateApplication(
            System.IO.Path.Combine(temp.Path, "config.json"),
            new StringReader(string.Empty),
            out var output,
            out var error);

        var exitCode = await fixture.Application.RunAsync(
            ["project", "discover", "--root", temp.Path, "--max-depth", "invalid", "--json"],
            inputIsRedirected: true,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Empty(error.ToString());
        using var json = JsonDocument.Parse(output.ToString());
        Assert.Equal("usage.invalid", json.RootElement.GetProperty("error").GetProperty("code").GetString());
    }
    private static CliApplicationFixture CreateApplication(
        string configurationPath,
        TextReader input,
        out StringWriter output,
        out StringWriter error,
        IRepositoryDiscovery? repositoryDiscovery = null)
    {
        output = new StringWriter();
        error = new StringWriter();
        var store = new JsonAppConfigurationStore(configurationPath);
        var registry = new ProjectRegistry(store);
        return new CliApplicationFixture(
            new CliApplication(registry, input, output, error, repositoryDiscovery: repositoryDiscovery),
            registry);
    }

    private sealed class CliApplicationFixture(CliApplication application, ProjectRegistry registry) : IDisposable
    {
        public CliApplication Application { get; } = application;

        public void Dispose() => registry.Dispose();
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
