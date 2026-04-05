using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Core.Abstractions;

public interface IAzureDiscoveryService
{
    Task<AzContextStatus> GetContextStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SubscriptionInfo>> GetSubscriptionsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ResourceGroupInfo>> GetResourceGroupsAsync(string subscriptionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CosmosAccountInfo>> GetCosmosAccountsAsync(
        string subscriptionId,
        string resourceGroup,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CosmosSqlDatabaseInfo>> GetSqlDatabasesAsync(
        string subscriptionId,
        string resourceGroup,
        string accountName,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CosmosContainerInfo>> GetSqlContainersAsync(
        string subscriptionId,
        string resourceGroup,
        string accountName,
        string databaseName,
        CancellationToken cancellationToken);
}