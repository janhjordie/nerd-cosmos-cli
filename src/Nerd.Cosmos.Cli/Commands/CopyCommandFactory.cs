using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Models;
using Nerd.Cosmos.Core.Planning;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;

namespace Nerd.Cosmos.Cli.Commands;

internal static class CopyCommandFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static Command Create(IAzureDiscoveryService discoveryService, ICopyPlanBuilder copyPlanBuilder, IAnsiConsole console)
    {
        var copyCommand = new Command("copy", "Plan or execute Cosmos DB copy workflows.");
        copyCommand.Subcommands.Add(CreateGuidedCommand(discoveryService, copyPlanBuilder, console));
        return copyCommand;
    }

    private static Command CreateGuidedCommand(IAzureDiscoveryService discoveryService, ICopyPlanBuilder copyPlanBuilder, IAnsiConsole console)
    {
        var command = new Command("guided", "Walk through a source-to-target copy and generate a dry-run execution plan.");

        var subscriptionOption = new Option<string?>("--subscription") { Description = "Azure subscription id or name to preselect." };
        var sourceResourceGroupOption = new Option<string?>("--source-resource-group") { Description = "Source resource group name." };
        var sourceAccountOption = new Option<string?>("--source-account") { Description = "Source Cosmos DB account name." };
        var sourceDatabaseOption = new Option<string?>("--source-database") { Description = "Source Cosmos DB SQL database name." };
        var sourceContainerOption = new Option<string?>("--source-container") { Description = "Source Cosmos DB container name." };
        var targetResourceGroupOption = new Option<string?>("--target-resource-group") { Description = "Target resource group name." };
        var targetAccountOption = new Option<string?>("--target-account") { Description = "Target Cosmos DB account name." };
        var targetDatabaseOption = new Option<string?>("--target-database") { Description = "Target Cosmos DB SQL database name." };
        var targetContainerOption = new Option<string?>("--target-container") { Description = "Target Cosmos DB container name." };
        var scopeOption = new Option<string?>("--scope") { Description = "Copy scope: full, query, or partition-key." };
        var queryOption = new Option<string?>("--query") { Description = "SQL query used when scope is query." };
        var partitionKeyOption = new Option<string?>("--partition-key") { Description = "Partition key value used when scope is partition-key." };
        var savePlanOption = new Option<string?>("--save-plan") { Description = "Optional path to write the generated plan JSON." };
        var createTargetOption = new Option<bool>("--create-target-if-missing")
        {
            Description = "Allow target container creation when the destination does not exist.",
            DefaultValueFactory = _ => true,
        };
        var outputOption = new Option<string>("--output")
        {
            Description = "Output format: table or json.",
            DefaultValueFactory = _ => "table",
        };

        command.Options.Add(subscriptionOption);
        command.Options.Add(sourceResourceGroupOption);
        command.Options.Add(sourceAccountOption);
        command.Options.Add(sourceDatabaseOption);
        command.Options.Add(sourceContainerOption);
        command.Options.Add(targetResourceGroupOption);
        command.Options.Add(targetAccountOption);
        command.Options.Add(targetDatabaseOption);
        command.Options.Add(targetContainerOption);
        command.Options.Add(scopeOption);
        command.Options.Add(queryOption);
        command.Options.Add(partitionKeyOption);
        command.Options.Add(savePlanOption);
        command.Options.Add(createTargetOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var sourceResourceGroup = parseResult.GetValue(sourceResourceGroupOption);
            var sourceAccount = parseResult.GetValue(sourceAccountOption);
            var sourceDatabase = parseResult.GetValue(sourceDatabaseOption);
            var sourceContainer = parseResult.GetValue(sourceContainerOption);
            var targetResourceGroup = parseResult.GetValue(targetResourceGroupOption);
            var targetAccount = parseResult.GetValue(targetAccountOption);
            var targetDatabase = parseResult.GetValue(targetDatabaseOption);
            var targetContainer = parseResult.GetValue(targetContainerOption);
            var scope = parseResult.GetValue(scopeOption);
            var query = parseResult.GetValue(queryOption);
            var partitionKey = parseResult.GetValue(partitionKeyOption);
            var savePlan = parseResult.GetValue(savePlanOption);
            var createTargetIfMissing = parseResult.GetValue(createTargetOption);
            var output = parseResult.GetValue(outputOption) ?? "table";

            var contextStatus = await discoveryService.GetContextStatusAsync(cancellationToken);
            if (!contextStatus.AzInstalled || !contextStatus.IsLoggedIn)
            {
                throw new InvalidOperationException(contextStatus.ErrorMessage ?? "Azure CLI is unavailable or not logged in. Run 'az login' first.");
            }

            var subscriptions = await discoveryService.GetSubscriptionsAsync(cancellationToken);
            var selectedSubscription = ResolveSubscription(subscriptions, subscription)
                ?? SelectionPrompts.Choose(console, "Select an Azure subscription", subscriptions, item => item.Name + " [" + item.Id + "]");

            var sourceGroup = await ResolveResourceGroupAsync(discoveryService, console, selectedSubscription, sourceResourceGroup, "Select the source resource group");
            var sourceAccountInfo = await ResolveAccountAsync(discoveryService, console, selectedSubscription, sourceGroup, sourceAccount, "Select the source Cosmos DB account");
            var sourceDatabaseInfo = await ResolveDatabaseAsync(discoveryService, console, selectedSubscription, sourceGroup, sourceAccountInfo, sourceDatabase, "Select the source SQL database");
            var sourceContainerInfo = await ResolveContainerAsync(discoveryService, console, selectedSubscription, sourceGroup, sourceAccountInfo, sourceDatabaseInfo, sourceContainer, "Select the source container");

            var targetGroup = await ResolveResourceGroupAsync(discoveryService, console, selectedSubscription, targetResourceGroup, "Select the target resource group");
            var targetAccountInfo = await ResolveAccountAsync(discoveryService, console, selectedSubscription, targetGroup, targetAccount, "Select the target Cosmos DB account");
            var targetDatabaseName = await ResolveTargetDatabaseNameAsync(discoveryService, console, selectedSubscription, targetGroup, targetAccountInfo, targetDatabase);
            var targetContainerResolution = await ResolveTargetContainerAsync(discoveryService, console, selectedSubscription, targetGroup, targetAccountInfo, targetDatabaseName, targetContainer);
            var copyScope = ResolveCopyScope(console, scope, query, partitionKey);

            var request = new GuidedCopyRequest(
                new ContainerLocator(selectedSubscription.Id, selectedSubscription.Name, sourceGroup.Name, sourceAccountInfo.Name, sourceDatabaseInfo.Name, sourceContainerInfo.Name),
                new ContainerLocator(selectedSubscription.Id, selectedSubscription.Name, targetGroup.Name, targetAccountInfo.Name, targetDatabaseName, targetContainerResolution.ContainerName),
                sourceContainerInfo,
                targetContainerResolution.Container,
                copyScope,
                createTargetIfMissing);

            var plan = copyPlanBuilder.Build(request);

            if (!string.IsNullOrWhiteSpace(savePlan))
            {
                var planJson = JsonSerializer.Serialize(plan, JsonOptions);
                await File.WriteAllTextAsync(savePlan, planJson, cancellationToken);
                console.MarkupLine($"Saved plan to [green]{savePlan}[/].");
            }

            if (string.Equals(output, "json", StringComparison.OrdinalIgnoreCase))
            {
                ConsoleRenderers.WriteJson(console, plan);
                return 0;
            }

            ConsoleRenderers.RenderCopyPlan(console, plan);
            console.MarkupLine("Execution is not wired in this first slice yet. The generated output is a dry-run plan you can review and save.");
            return 0;
        });

        return command;
    }

    private static SubscriptionInfo? ResolveSubscription(IReadOnlyList<SubscriptionInfo> subscriptions, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return subscriptions.FirstOrDefault(item => item.IsDefault);
        }

        return subscriptions.FirstOrDefault(item =>
            string.Equals(item.Id, value, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Name, value, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<ResourceGroupInfo> ResolveResourceGroupAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        string? requestedName,
        string promptTitle)
    {
        var groups = await discoveryService.GetResourceGroupsAsync(subscription.Id, CancellationToken.None);
        return ResolveOrChoose(groups, requestedName, promptTitle, console, item => item.Name);
    }

    private static async Task<CosmosAccountInfo> ResolveAccountAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        ResourceGroupInfo resourceGroup,
        string? requestedName,
        string promptTitle)
    {
        var accounts = await discoveryService.GetCosmosAccountsAsync(subscription.Id, resourceGroup.Name, CancellationToken.None);
        return ResolveOrChoose(accounts, requestedName, promptTitle, console, item => item.Name);
    }

    private static async Task<CosmosSqlDatabaseInfo> ResolveDatabaseAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        ResourceGroupInfo resourceGroup,
        CosmosAccountInfo account,
        string? requestedName,
        string promptTitle)
    {
        var databases = await discoveryService.GetSqlDatabasesAsync(subscription.Id, resourceGroup.Name, account.Name, CancellationToken.None);
        return ResolveOrChoose(databases, requestedName, promptTitle, console, item => item.Name);
    }

    private static async Task<CosmosContainerInfo> ResolveContainerAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        ResourceGroupInfo resourceGroup,
        CosmosAccountInfo account,
        CosmosSqlDatabaseInfo database,
        string? requestedName,
        string promptTitle)
    {
        var containers = await discoveryService.GetSqlContainersAsync(subscription.Id, resourceGroup.Name, account.Name, database.Name, CancellationToken.None);
        return ResolveOrChoose(containers, requestedName, promptTitle, console, item => item.Name + " [" + item.PartitionKeyPath + "]");
    }

    private static async Task<string> ResolveTargetDatabaseNameAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        ResourceGroupInfo targetGroup,
        CosmosAccountInfo targetAccount,
        string? requestedDatabase)
    {
        var databases = await discoveryService.GetSqlDatabasesAsync(subscription.Id, targetGroup.Name, targetAccount.Name, CancellationToken.None);
        if (!string.IsNullOrWhiteSpace(requestedDatabase))
        {
            return requestedDatabase;
        }

        if (databases.Count == 0)
        {
            return SelectionPrompts.AskRequired(console, "Enter the target SQL database name");
        }

        var sentinel = new CosmosSqlDatabaseInfo("<create new database>", targetAccount.Name, targetGroup.Name);
        var selection = SelectionPrompts.Choose(console, "Select the target SQL database", databases.Concat([sentinel]).ToArray(), item => item.Name);
        return selection.Name == sentinel.Name
            ? SelectionPrompts.AskRequired(console, "Enter the new target SQL database name")
            : selection.Name;
    }

    private static async Task<(string ContainerName, CosmosContainerInfo? Container)> ResolveTargetContainerAsync(
        IAzureDiscoveryService discoveryService,
        IAnsiConsole console,
        SubscriptionInfo subscription,
        ResourceGroupInfo targetGroup,
        CosmosAccountInfo targetAccount,
        string targetDatabaseName,
        string? requestedContainer)
    {
        var containers = await discoveryService.GetSqlContainersAsync(subscription.Id, targetGroup.Name, targetAccount.Name, targetDatabaseName, CancellationToken.None);

        if (!string.IsNullOrWhiteSpace(requestedContainer))
        {
            var match = containers.FirstOrDefault(item => string.Equals(item.Name, requestedContainer, StringComparison.OrdinalIgnoreCase));
            return (requestedContainer, match);
        }

        if (containers.Count == 0)
        {
            var containerName = SelectionPrompts.AskRequired(console, "Enter the target container name");
            return (containerName, null);
        }

        var sentinel = new CosmosContainerInfo("<create new container>", targetDatabaseName, targetAccount.Name, targetGroup.Name, string.Empty, null, false);
        var selection = SelectionPrompts.Choose(console, "Select the target container", containers.Concat([sentinel]).ToArray(), item => item.Name);
        if (selection.Name == sentinel.Name)
        {
            var containerName = SelectionPrompts.AskRequired(console, "Enter the new target container name");
            return (containerName, null);
        }

        return (selection.Name, selection);
    }

    private static CopyScope ResolveCopyScope(IAnsiConsole console, string? requestedScope, string? query, string? partitionKey)
    {
        var normalizedScope = requestedScope?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedScope))
        {
            normalizedScope = SelectionPrompts.Choose(
                console,
                "Select the copy scope",
                new[] { "full", "query", "partition-key" },
                item => item);
        }

        return normalizedScope switch
        {
            "full" => new CopyScope(CopyScopeMode.Full),
            "query" => new CopyScope(CopyScopeMode.Query, query ?? SelectionPrompts.AskRequired(console, "Enter the SQL query for the copy scope")),
            "partition-key" => new CopyScope(CopyScopeMode.PartitionKey, null, partitionKey ?? SelectionPrompts.AskRequired(console, "Enter the partition key value")),
            _ => throw new InvalidOperationException("Scope must be one of: full, query, partition-key."),
        };
    }

    private static T ResolveOrChoose<T>(
        IReadOnlyList<T> items,
        string? requestedName,
        string promptTitle,
        IAnsiConsole console,
        Func<T, string> label)
        where T : notnull
    {
        if (!string.IsNullOrWhiteSpace(requestedName))
        {
            var match = items.FirstOrDefault(item => string.Equals(label(item).Split(' ')[0], requestedName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(GetName(item), requestedName, StringComparison.OrdinalIgnoreCase));

            if (match is not null)
            {
                return match;
            }

            throw new InvalidOperationException($"Could not resolve '{requestedName}' for '{promptTitle}'.");
        }

        return SelectionPrompts.Choose(console, promptTitle, items, label);
    }

    private static string GetName<T>(T item)
    {
        return item switch
        {
            ResourceGroupInfo group => group.Name,
            CosmosAccountInfo account => account.Name,
            CosmosSqlDatabaseInfo database => database.Name,
            CosmosContainerInfo container => container.Name,
            _ => item?.ToString() ?? string.Empty,
        };
    }
}