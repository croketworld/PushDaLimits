using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.Git;

var pathProvider = new DefaultUserConfigurationPathProvider();
var configurationStore = new JsonAppConfigurationStore(pathProvider.GetConfigurationFilePath());
var projectRegistry = new ProjectRegistry(configurationStore, new AppConfigurationValidator());
var gitRunner = new GitCommandRunner();
var gitStatusService = new GitStatusService(projectRegistry, new GitRepositoryInspector(gitRunner));
var application = new CliApplication(
    projectRegistry,
    Console.In,
    Console.Out,
    Console.Error,
    gitStatusService: gitStatusService,
    repositoryDiscovery: new GitRepositoryDiscovery());

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

return await application.RunAsync(args, Console.IsInputRedirected, cancellation.Token);
