using Nerd.Cosmos.Cli.Commands;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Planning;
using Nerd.Cosmos.Azure.AzCli;
using Nerd.Cosmos.Azure.Discovery;
using Spectre.Console;
using System.CommandLine;

IAnsiConsole console = AnsiConsole.Console;
IAzureDiscoveryService discoveryService = new AzureDiscoveryService(new ProcessAzCliRunner());
ICopyPlanBuilder copyPlanBuilder = new CopyPlanBuilder();

var rootCommand = new RootCommand("Guided Azure Cosmos DB CLI for discovery, copy planning, and migration workflows.");

rootCommand.Subcommands.Add(DiscoverCommandFactory.Create(discoveryService, console));
rootCommand.Subcommands.Add(CopyCommandFactory.Create(discoveryService, copyPlanBuilder, console));

return await rootCommand.Parse(args).InvokeAsync();
