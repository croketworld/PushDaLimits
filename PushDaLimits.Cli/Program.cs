using PushDaLimits.Cli;
using PushDaLimits.Core.Configuration;
using PushDaLimits.Core.Projects;
using PushDaLimits.Infrastructure.Configuration;

var pathProvider = new DefaultUserConfigurationPathProvider();
var configurationStore = new JsonAppConfigurationStore(pathProvider.GetConfigurationFilePath());
var projectRegistry = new ProjectRegistry(configurationStore, new AppConfigurationValidator());
var application = new CliApplication(projectRegistry, Console.In, Console.Out, Console.Error);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

return await application.RunAsync(args, Console.IsInputRedirected, cancellation.Token);
