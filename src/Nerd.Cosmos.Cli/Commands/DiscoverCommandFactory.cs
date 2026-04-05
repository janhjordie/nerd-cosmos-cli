using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Core.Abstractions;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.Parsing;

namespace Nerd.Cosmos.Cli.Commands;

internal static class DiscoverCommandFactory
{
    public static Command Create(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var discoverCommand = new Command("discover", "Inspect Azure subscriptions, resource groups, Cosmos DB accounts, databases, and containers.");

        discoverCommand.Subcommands.Add(CreateStatusCommand(discoveryService, console));
        discoverCommand.Subcommands.Add(CreateSubscriptionsCommand(discoveryService, console));
        discoverCommand.Subcommands.Add(CreateResourceGroupsCommand(discoveryService, console));
        discoverCommand.Subcommands.Add(CreateAccountsCommand(discoveryService, console));
        discoverCommand.Subcommands.Add(CreateDatabasesCommand(discoveryService, console));
        discoverCommand.Subcommands.Add(CreateContainersCommand(discoveryService, console));

        return discoverCommand;
    }

    private static Command CreateStatusCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("status", "Check Azure CLI availability and current login context.");
        var outputOption = CreateOutputOption();
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var output = parseResult.GetValue(outputOption) ?? "table";
            var status = await discoveryService.GetContextStatusAsync(cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, status);
                return 0;
            }

            ConsoleRenderers.RenderStatus(console, status);
            return 0;
        });

        return command;
    }

    private static Command CreateSubscriptionsCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("subscriptions", "List available Azure subscriptions.");
        var outputOption = CreateOutputOption();
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var output = parseResult.GetValue(outputOption) ?? "table";
            var subscriptions = await discoveryService.GetSubscriptionsAsync(cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, subscriptions);
                return 0;
            }

            ConsoleRenderers.RenderSubscriptions(console, subscriptions);
            return 0;
        });

        return command;
    }

    private static Command CreateResourceGroupsCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("resource-groups", "List resource groups for a subscription.");
        var subscriptionOption = new Option<string>("--subscription") { Description = "Azure subscription id." };
        var outputOption = CreateOutputOption();
        command.Options.Add(subscriptionOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var output = parseResult.GetValue(outputOption) ?? "table";
            var groups = await discoveryService.GetResourceGroupsAsync(subscription!, cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, groups);
                return 0;
            }

            ConsoleRenderers.RenderResourceGroups(console, groups);
            return 0;
        });

        return command;
    }

    private static Command CreateAccountsCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("accounts", "List Cosmos DB accounts in a resource group.");
        var subscriptionOption = new Option<string>("--subscription") { Description = "Azure subscription id." };
        var resourceGroupOption = new Option<string>("--resource-group") { Description = "Azure resource group name." };
        var outputOption = CreateOutputOption();
        command.Options.Add(subscriptionOption);
        command.Options.Add(resourceGroupOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var resourceGroup = parseResult.GetValue(resourceGroupOption);
            var output = parseResult.GetValue(outputOption) ?? "table";
            var accounts = await discoveryService.GetCosmosAccountsAsync(subscription!, resourceGroup!, cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, accounts);
                return 0;
            }

            ConsoleRenderers.RenderAccounts(console, accounts);
            return 0;
        });

        return command;
    }

    private static Command CreateDatabasesCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("databases", "List SQL databases in a Cosmos DB account.");
        var subscriptionOption = new Option<string>("--subscription") { Description = "Azure subscription id." };
        var resourceGroupOption = new Option<string>("--resource-group") { Description = "Azure resource group name." };
        var accountOption = new Option<string>("--account") { Description = "Cosmos DB account name." };
        var outputOption = CreateOutputOption();
        command.Options.Add(subscriptionOption);
        command.Options.Add(resourceGroupOption);
        command.Options.Add(accountOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var resourceGroup = parseResult.GetValue(resourceGroupOption);
            var account = parseResult.GetValue(accountOption);
            var output = parseResult.GetValue(outputOption) ?? "table";
            var databases = await discoveryService.GetSqlDatabasesAsync(subscription!, resourceGroup!, account!, cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, databases);
                return 0;
            }

            ConsoleRenderers.RenderDatabases(console, databases);
            return 0;
        });

        return command;
    }

    private static Command CreateContainersCommand(IAzureDiscoveryService discoveryService, IAnsiConsole console)
    {
        var command = new Command("containers", "List SQL containers in a Cosmos DB database.");
        var subscriptionOption = new Option<string>("--subscription") { Description = "Azure subscription id." };
        var resourceGroupOption = new Option<string>("--resource-group") { Description = "Azure resource group name." };
        var accountOption = new Option<string>("--account") { Description = "Cosmos DB account name." };
        var databaseOption = new Option<string>("--database") { Description = "Cosmos DB SQL database name." };
        var outputOption = CreateOutputOption();
        command.Options.Add(subscriptionOption);
        command.Options.Add(resourceGroupOption);
        command.Options.Add(accountOption);
        command.Options.Add(databaseOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var resourceGroup = parseResult.GetValue(resourceGroupOption);
            var account = parseResult.GetValue(accountOption);
            var database = parseResult.GetValue(databaseOption);
            var output = parseResult.GetValue(outputOption) ?? "table";
            var containers = await discoveryService.GetSqlContainersAsync(subscription!, resourceGroup!, account!, database!, cancellationToken);
            if (IsJson(output))
            {
                ConsoleRenderers.WriteJson(console, containers);
                return 0;
            }

            ConsoleRenderers.RenderContainers(console, containers);
            return 0;
        });

        return command;
    }

    private static Option<string> CreateOutputOption()
    {
        return new Option<string>("--output")
        {
            Description = "Output format: table or json.",
            DefaultValueFactory = _ => "table",
        };
    }

    private static bool IsJson(string output)
    {
        return string.Equals(output, "json", StringComparison.OrdinalIgnoreCase);
    }
}