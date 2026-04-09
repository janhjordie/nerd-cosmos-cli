using FluentAssertions;
using Nerd.Cosmos.Cli.Workflows;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Models;
using Nerd.Cosmos.Core.Planning;
using Spectre.Console.Testing;

namespace Nerd.Cosmos.Tests.Cli;

public sealed class CopyPlanningWorkflowTests
{
    [Fact]
    public async Task RunAsync_ShouldReturnHelpfulMessageWhenNoCosmosAccountsExistInSourceGroup()
    {
        var discoveryService = new FakeAzureDiscoveryService
        {
            ContextStatus = new AzContextStatus(true, true, "sub-1", "Sub One", null),
            Subscriptions = [new SubscriptionInfo("sub-1", "Sub One", true)],
            ResourceGroups = [new ResourceGroupInfo("rg-empty", "northeurope")],
            Accounts = []
        };

        var workflow = new CopyPlanningWorkflow(discoveryService, new CopyPlanBuilder(), new TestConsole());

        var act = () => workflow.RunAsync(
            new CopyPlanningOptions(
                "sub-1",
                "rg-empty",
                null,
                null,
                null,
                "rg-empty",
                null,
                null,
                null,
                null,
                null,
                null,
                false,
                [],
                null,
                true,
                "table",
                false),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("No Cosmos DB accounts were found in resource group 'rg-empty'.");
    }

    private sealed class FakeAzureDiscoveryService : IAzureDiscoveryService
    {
        public AzContextStatus ContextStatus { get; init; } = new(true, true, null, null, null);
        public IReadOnlyList<SubscriptionInfo> Subscriptions { get; init; } = [];
        public IReadOnlyList<ResourceGroupInfo> ResourceGroups { get; init; } = [];
        public IReadOnlyList<CosmosAccountInfo> Accounts { get; init; } = [];
        public IReadOnlyList<CosmosSqlDatabaseInfo> Databases { get; init; } = [];
        public IReadOnlyList<CosmosContainerInfo> Containers { get; init; } = [];

        public Task<AzContextStatus> GetContextStatusAsync(CancellationToken cancellationToken) => Task.FromResult(ContextStatus);

        public Task<IReadOnlyList<SubscriptionInfo>> GetSubscriptionsAsync(CancellationToken cancellationToken) => Task.FromResult(Subscriptions);

        public Task<IReadOnlyList<ResourceGroupInfo>> GetResourceGroupsAsync(string subscriptionId, CancellationToken cancellationToken) => Task.FromResult(ResourceGroups);

        public Task<IReadOnlyList<CosmosAccountInfo>> GetCosmosAccountsAsync(string subscriptionId, string resourceGroup, CancellationToken cancellationToken) => Task.FromResult(Accounts);

        public Task<IReadOnlyList<CosmosSqlDatabaseInfo>> GetSqlDatabasesAsync(string subscriptionId, string resourceGroup, string accountName, CancellationToken cancellationToken) => Task.FromResult(Databases);

        public Task<IReadOnlyList<CosmosContainerInfo>> GetSqlContainersAsync(string subscriptionId, string resourceGroup, string accountName, string databaseName, CancellationToken cancellationToken) => Task.FromResult(Containers);
    }
}