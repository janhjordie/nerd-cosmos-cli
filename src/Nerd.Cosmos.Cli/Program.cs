using Nerd.Cosmos.Cli.Commands;
using Nerd.Cosmos.Cli.Workflows;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Execution;
using Nerd.Cosmos.Core.Planning;
using Nerd.Cosmos.Azure.AzCli;
using Nerd.Cosmos.Azure.Discovery;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.Parsing;

IAnsiConsole console = AnsiConsole.Console;
IAzureDiscoveryService discoveryService = new AzureDiscoveryService(new ProcessAzCliRunner());
ICopyPlanBuilder copyPlanBuilder = new CopyPlanBuilder();
ICopyExecutor copyExecutor = new CopyExecutor();
var copyPlanningWorkflow = new CopyPlanningWorkflow(discoveryService, copyPlanBuilder, console);

var rootCommand = new RootCommand("Guided Azure Cosmos DB CLI for discovery, copy planning, and migration workflows.");
var altScreenOption = new Option<string>("--alt-screen")
{
    Description = "Interactive startup screen mode: on or off.",
    DefaultValueFactory = _ => "on",
};

rootCommand.Options.Add(altScreenOption);

rootCommand.Subcommands.Add(DiscoverCommandFactory.Create(discoveryService, console));
rootCommand.Subcommands.Add(CopyCommandFactory.Create(copyPlanningWorkflow, copyExecutor, console));

rootCommand.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
{
	var altScreen = parseResult.GetValue(altScreenOption) ?? "on";
	var app = new InteractiveApp(console, discoveryService, copyPlanningWorkflow, copyExecutor, !string.Equals(altScreen, "off", StringComparison.OrdinalIgnoreCase));
	return await app.RunAsync(cancellationToken);
});

return await rootCommand.Parse(args).InvokeAsync();
