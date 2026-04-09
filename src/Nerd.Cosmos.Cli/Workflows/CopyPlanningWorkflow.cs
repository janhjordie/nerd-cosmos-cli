using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Models;
using Nerd.Cosmos.Core.Planning;
using Spectre.Console;
using System.Text.Json;

namespace Nerd.Cosmos.Cli.Workflows;

internal sealed class CopyPlanningWorkflow(
    IAzureDiscoveryService discoveryService,
    ICopyPlanBuilder copyPlanBuilder,
    IAnsiConsole console)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly IAzureDiscoveryService _discoveryService = discoveryService;
    private readonly ICopyPlanBuilder _copyPlanBuilder = copyPlanBuilder;
    private readonly IAnsiConsole _console = console;

    public async Task<CopyPlanningResult> RunAsync(CopyPlanningOptions options, CancellationToken cancellationToken)
    {
        var contextStatus = await _discoveryService.GetContextStatusAsync(cancellationToken);
        if (!contextStatus.AzInstalled || !contextStatus.IsLoggedIn)
        {
            throw new InvalidOperationException(contextStatus.ErrorMessage ?? "Azure CLI is unavailable or not logged in. Run 'az login' first.");
        }

        var subscriptions = await _discoveryService.GetSubscriptionsAsync(cancellationToken);
        var selectedSubscription = ResolveSubscription(subscriptions, options.Subscription)
            ?? SelectionPrompts.Choose(_console, "Select an Azure subscription", subscriptions, item => item.Name + " [" + item.Id + "]");

        var sourceGroup = await ResolveResourceGroupAsync(selectedSubscription, options.SourceResourceGroup, "Select the source resource group", cancellationToken);
        var sourceAccount = await ResolveAccountAsync(selectedSubscription, sourceGroup, options.SourceAccount, "Select the source Cosmos DB account", cancellationToken);
        var sourceDatabase = await ResolveDatabaseAsync(selectedSubscription, sourceGroup, sourceAccount, options.SourceDatabase, "Select the source SQL database", cancellationToken);

        var targetGroup = await ResolveResourceGroupAsync(selectedSubscription, options.TargetResourceGroup, "Select the target resource group", cancellationToken);
        var targetAccount = await ResolveAccountAsync(selectedSubscription, targetGroup, options.TargetAccount, "Select the target Cosmos DB account", cancellationToken);
        var targetDatabaseName = await ResolveTargetDatabaseNameAsync(selectedSubscription, targetGroup, targetAccount, options.TargetDatabase, cancellationToken);

        var sourceContainers = await _discoveryService.GetSqlContainersAsync(selectedSubscription.Id, sourceGroup.Name, sourceAccount.Name, sourceDatabase.Name, cancellationToken);
        if (sourceContainers.Count == 0)
        {
            throw new InvalidOperationException($"No source containers were found in database '{sourceDatabase.Name}'.");
        }

        var targetContainers = await _discoveryService.GetSqlContainersAsync(selectedSubscription.Id, targetGroup.Name, targetAccount.Name, targetDatabaseName, cancellationToken);
        var selectionMode = ResolveSelectionMode(options, sourceContainers);
        var selectedSourceContainers = ResolveSourceContainers(options, selectionMode, sourceContainers);
        var copyScope = ResolveCopyScope(options.Scope, options.Query, options.PartitionKey, selectionMode);

        var plans = new List<CopyPlan>();

        foreach (var sourceContainer in selectedSourceContainers)
        {
            var targetResolution = ResolveTargetContainer(selectionMode, options, sourceContainer, targetContainers);

            var request = new GuidedCopyRequest(
                new ContainerLocator(selectedSubscription.Id, selectedSubscription.Name, sourceGroup.Name, sourceAccount.Name, sourceDatabase.Name, sourceContainer.Name, sourceAccount.Endpoint),
                new ContainerLocator(selectedSubscription.Id, selectedSubscription.Name, targetGroup.Name, targetAccount.Name, targetDatabaseName, targetResolution.ContainerName, targetAccount.Endpoint),
                sourceContainer,
                targetResolution.TargetContainer,
                copyScope,
                options.CreateTargetIfMissing);

            plans.Add(_copyPlanBuilder.Build(request));
        }

        var issues = plans.SelectMany(plan => plan.Issues).Distinct().ToArray();
        var summary = BuildBatchSummary(selectionMode, sourceDatabase.Name, targetDatabaseName, plans.Count);
        var batch = new CopyPlanBatch(
            selectionMode,
            plans,
            plans.All(plan => plan.CanExecute),
            summary,
            issues);

        if (!string.IsNullOrWhiteSpace(options.SavePlanPath))
        {
            await File.WriteAllTextAsync(options.SavePlanPath, JsonSerializer.Serialize(batch, JsonOptions), cancellationToken);
            _console.MarkupLine($"Saved plan to [green]{options.SavePlanPath}[/].");
        }

        return new CopyPlanningResult(selectedSubscription, batch);
    }

    private ContainerSelectionMode ResolveSelectionMode(CopyPlanningOptions options, IReadOnlyList<CosmosContainerInfo> sourceContainers)
    {
        if (options.AllContainers)
        {
            return ContainerSelectionMode.All;
        }

        if (options.SourceContainers.Count > 1)
        {
            return ContainerSelectionMode.Multiple;
        }

        if (options.SourceContainers.Count == 1 || !string.IsNullOrWhiteSpace(options.SourceContainer))
        {
            return ContainerSelectionMode.Single;
        }

        if (!options.InteractiveShell)
        {
            return ContainerSelectionMode.Single;
        }

        return SelectionPrompts.Choose(
            _console,
            "How should the source containers be selected?",
            new[] { ContainerSelectionMode.Single, ContainerSelectionMode.Multiple, ContainerSelectionMode.All },
            mode => mode switch
            {
                ContainerSelectionMode.Single => "Single container",
                ContainerSelectionMode.Multiple => "Specific containers",
                ContainerSelectionMode.All => "All containers in the source database",
                _ => mode.ToString(),
            });
    }

    private IReadOnlyList<CosmosContainerInfo> ResolveSourceContainers(
        CopyPlanningOptions options,
        ContainerSelectionMode mode,
        IReadOnlyList<CosmosContainerInfo> sourceContainers)
    {
        return mode switch
        {
            ContainerSelectionMode.All => sourceContainers,
            ContainerSelectionMode.Multiple => ResolveSpecificSourceContainers(options, sourceContainers),
            _ => [ResolveSingleSourceContainer(options, sourceContainers)],
        };
    }

    private IReadOnlyList<CosmosContainerInfo> ResolveSpecificSourceContainers(CopyPlanningOptions options, IReadOnlyList<CosmosContainerInfo> sourceContainers)
    {
        if (options.SourceContainers.Count > 0)
        {
            var matched = sourceContainers.Where(container => options.SourceContainers.Contains(container.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (matched.Length != options.SourceContainers.Count)
            {
                throw new InvalidOperationException("One or more requested source containers could not be resolved.");
            }

            return matched;
        }

        return SelectionPrompts.ChooseMany(_console, "Select the source containers", sourceContainers, item => item.Name + " [" + item.PartitionKeyPath + "]");
    }

    private CosmosContainerInfo ResolveSingleSourceContainer(CopyPlanningOptions options, IReadOnlyList<CosmosContainerInfo> sourceContainers)
    {
        if (!string.IsNullOrWhiteSpace(options.SourceContainer))
        {
            return ResolveByName(sourceContainers, options.SourceContainer, "source container");
        }

        if (options.SourceContainers.Count == 1)
        {
            return ResolveByName(sourceContainers, options.SourceContainers[0], "source container");
        }

        return SelectionPrompts.Choose(_console, "Select the source container", sourceContainers, item => item.Name + " [" + item.PartitionKeyPath + "]");
    }

    private (string ContainerName, CosmosContainerInfo? TargetContainer) ResolveTargetContainer(
        ContainerSelectionMode mode,
        CopyPlanningOptions options,
        CosmosContainerInfo sourceContainer,
        IReadOnlyList<CosmosContainerInfo> targetContainers)
    {
        if (mode is ContainerSelectionMode.Multiple or ContainerSelectionMode.All)
        {
            var matched = targetContainers.FirstOrDefault(item => string.Equals(item.Name, sourceContainer.Name, StringComparison.OrdinalIgnoreCase));
            return (sourceContainer.Name, matched);
        }

        if (!string.IsNullOrWhiteSpace(options.TargetContainer))
        {
            var matched = targetContainers.FirstOrDefault(item => string.Equals(item.Name, options.TargetContainer, StringComparison.OrdinalIgnoreCase));
            return (options.TargetContainer, matched);
        }

        if (!options.InteractiveShell)
        {
            var matched = targetContainers.FirstOrDefault(item => string.Equals(item.Name, sourceContainer.Name, StringComparison.OrdinalIgnoreCase));
            return (matched?.Name ?? sourceContainer.Name, matched);
        }

        var useSameName = SelectionPrompts.Confirm(_console, $"Use the same target container name for '{sourceContainer.Name}'?", true);
        if (useSameName)
        {
            var sameNameMatch = targetContainers.FirstOrDefault(item => string.Equals(item.Name, sourceContainer.Name, StringComparison.OrdinalIgnoreCase));
            return (sourceContainer.Name, sameNameMatch);
        }

        if (targetContainers.Count == 0)
        {
            var newContainer = SelectionPrompts.AskRequired(_console, "Enter the target container name");
            return (newContainer, null);
        }

        var sentinel = new CosmosContainerInfo("<create new container>", sourceContainer.DatabaseName, sourceContainer.AccountName, sourceContainer.ResourceGroup, string.Empty, null, false);
        var selection = SelectionPrompts.Choose(_console, "Select the target container", targetContainers.Concat([sentinel]).ToArray(), item => item.Name);
        if (selection.Name == sentinel.Name)
        {
            var newContainer = SelectionPrompts.AskRequired(_console, "Enter the new target container name");
            return (newContainer, null);
        }

        return (selection.Name, selection);
    }

    private CopyScope ResolveCopyScope(string? requestedScope, string? query, string? partitionKey, ContainerSelectionMode selectionMode)
    {
        if (selectionMode is ContainerSelectionMode.Multiple or ContainerSelectionMode.All)
        {
            return new CopyScope(CopyScopeMode.Full);
        }

        var normalizedScope = requestedScope?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedScope))
        {
            normalizedScope = SelectionPrompts.Choose(
                _console,
                "Select the copy scope",
                new[] { "full", "query", "partition-key" },
                item => item);
        }

        return normalizedScope switch
        {
            "full" => new CopyScope(CopyScopeMode.Full),
            "query" => new CopyScope(CopyScopeMode.Query, query ?? SelectionPrompts.AskRequired(_console, "Enter the SQL query for the copy scope")),
            "partition-key" => new CopyScope(CopyScopeMode.PartitionKey, null, partitionKey ?? SelectionPrompts.AskRequired(_console, "Enter the partition key value")),
            _ => throw new InvalidOperationException("Scope must be one of: full, query, partition-key."),
        };
    }

    private static string BuildBatchSummary(ContainerSelectionMode selectionMode, string sourceDatabase, string targetDatabase, int planCount)
    {
        return $"Planned {planCount} {(selectionMode == ContainerSelectionMode.Single ? "container" : "containers")} from database '{sourceDatabase}' to '{targetDatabase}'.";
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

    private async Task<ResourceGroupInfo> ResolveResourceGroupAsync(SubscriptionInfo subscription, string? requestedName, string promptTitle, CancellationToken cancellationToken)
    {
        var groups = await _discoveryService.GetResourceGroupsAsync(subscription.Id, cancellationToken);
        return ResolveOrChoose(groups, requestedName, promptTitle, item => item.Name, $"No resource groups were found in subscription '{subscription.Name}'.");
    }

    private async Task<CosmosAccountInfo> ResolveAccountAsync(SubscriptionInfo subscription, ResourceGroupInfo resourceGroup, string? requestedName, string promptTitle, CancellationToken cancellationToken)
    {
        var accounts = await _discoveryService.GetCosmosAccountsAsync(subscription.Id, resourceGroup.Name, cancellationToken);
        return ResolveOrChoose(accounts, requestedName, promptTitle, item => item.Name, $"No Cosmos DB accounts were found in resource group '{resourceGroup.Name}'.");
    }

    private async Task<CosmosSqlDatabaseInfo> ResolveDatabaseAsync(SubscriptionInfo subscription, ResourceGroupInfo resourceGroup, CosmosAccountInfo account, string? requestedName, string promptTitle, CancellationToken cancellationToken)
    {
        var databases = await _discoveryService.GetSqlDatabasesAsync(subscription.Id, resourceGroup.Name, account.Name, cancellationToken);
        return ResolveOrChoose(databases, requestedName, promptTitle, item => item.Name, $"No SQL databases were found in Cosmos account '{account.Name}'.");
    }

    private async Task<string> ResolveTargetDatabaseNameAsync(SubscriptionInfo subscription, ResourceGroupInfo targetGroup, CosmosAccountInfo targetAccount, string? requestedDatabase, CancellationToken cancellationToken)
    {
        var databases = await _discoveryService.GetSqlDatabasesAsync(subscription.Id, targetGroup.Name, targetAccount.Name, cancellationToken);
        if (!string.IsNullOrWhiteSpace(requestedDatabase))
        {
            return requestedDatabase;
        }

        if (databases.Count == 0)
        {
            return SelectionPrompts.AskRequired(_console, "Enter the target SQL database name");
        }

        var sentinel = new CosmosSqlDatabaseInfo("<create new database>", targetAccount.Name, targetGroup.Name);
        var selection = SelectionPrompts.Choose(_console, "Select the target SQL database", databases.Concat([sentinel]).ToArray(), item => item.Name);
        return selection.Name == sentinel.Name
            ? SelectionPrompts.AskRequired(_console, "Enter the new target SQL database name")
            : selection.Name;
    }

    private T ResolveOrChoose<T>(IReadOnlyList<T> items, string? requestedName, string promptTitle, Func<T, string> label, string emptyMessage)
        where T : notnull
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException(emptyMessage);
        }

        if (!string.IsNullOrWhiteSpace(requestedName))
        {
            return ResolveByName(items, requestedName, promptTitle);
        }

        return SelectionPrompts.Choose(_console, promptTitle, items, label);
    }

    private static T ResolveByName<T>(IReadOnlyList<T> items, string requestedName, string label)
    {
        var match = items.FirstOrDefault(item => string.Equals(GetName(item), requestedName, StringComparison.OrdinalIgnoreCase));
        return match is not null
            ? match
            : throw new InvalidOperationException($"Could not resolve '{requestedName}' for '{label}'.");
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

internal sealed record CopyPlanningResult(SubscriptionInfo Subscription, CopyPlanBatch Batch);

internal sealed record CopyPlanningOptions(
    string? Subscription,
    string? SourceResourceGroup,
    string? SourceAccount,
    string? SourceDatabase,
    string? SourceContainer,
    string? TargetResourceGroup,
    string? TargetAccount,
    string? TargetDatabase,
    string? TargetContainer,
    string? Scope,
    string? Query,
    string? PartitionKey,
    bool AllContainers,
    IReadOnlyList<string> SourceContainers,
    string? SavePlanPath,
    bool CreateTargetIfMissing,
    string Output,
    bool InteractiveShell)
{
    public static IReadOnlyList<string> ParseContainers(string? raw)
    {
        return string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}