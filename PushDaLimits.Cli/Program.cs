using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.AgentExchange;
using PushDaLimits.Core.Git;
using PushDaLimits.Core.Projects;
using PushDaLimits.Core.TestProfiles;
using PushDaLimits.Infrastructure.Configuration;
using PushDaLimits.Infrastructure.AgentExchange;
using PushDaLimits.Infrastructure.Git;
using PushDaLimits.Infrastructure.TestProfiles;

var pathProvider = new DefaultUserConfigurationPathProvider();
var configurationStore = new JsonAppConfigurationStore(pathProvider.GetConfigurationFilePath());
using var projectRegistry = new ProjectRegistry(configurationStore);
var gitRunner = new GitCommandRunner();
var gitStatusService = new GitStatusService(projectRegistry, new GitRepositoryInspector(gitRunner));
var exchangeStore = new FileAgentExchangeStore();
var testProfileService = new TestProfileService(
    projectRegistry,
    gitStatusService,
    new ProcessTestProfileRunner(),
    exchangeStore,
    exchangeStore);
var application = new CliApplication(
    projectRegistry,
    Console.In,
    Console.Out,
    Console.Error,
    gitStatusService: gitStatusService,
    repositoryDiscovery: new GitRepositoryDiscovery(),
    agentExchangeService: new AgentExchangeService(
        projectRegistry,
        gitStatusService,
        exchangeStore,
        testProfileService: testProfileService),
    testProfileService: testProfileService);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

return await application.RunAsync(args, Console.IsInputRedirected, cancellation.Token).ConfigureAwait(false);
