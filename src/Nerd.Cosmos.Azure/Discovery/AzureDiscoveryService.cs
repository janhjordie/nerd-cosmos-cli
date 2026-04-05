using Nerd.Cosmos.Azure.AzCli;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Models;
using System.Text.Json;

namespace Nerd.Cosmos.Azure.Discovery;

public sealed class AzureDiscoveryService(IAzCliRunner azCliRunner) : IAzureDiscoveryService
{
    private readonly IAzCliRunner _azCliRunner = azCliRunner;

    public async Task<AzContextStatus> GetContextStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            var versionResult = await _azCliRunner.RunAsync(["version"], cancellationToken);
            if (!versionResult.IsSuccess)
            {
                return new AzContextStatus(false, false, null, null, versionResult.StandardError);
            }
        }
        catch (InvalidOperationException exception)
        {
            return new AzContextStatus(false, false, null, null, exception.Message);
        }

        var accountResult = await _azCliRunner.RunJsonAsync(["account", "show"], cancellationToken);
        if (!accountResult.IsSuccess)
        {
            return new AzContextStatus(true, false, null, null, accountResult.StandardError);
        }

        using var document = JsonDocument.Parse(accountResult.StandardOutput);
        var root = document.RootElement;

        return new AzContextStatus(
            true,
            true,
            GetString(root, "id"),
            GetString(root, "name"),
            null);
    }

    public async Task<IReadOnlyList<SubscriptionInfo>> GetSubscriptionsAsync(CancellationToken cancellationToken)
    {
        var result = await RequireJsonAsync(["account", "list"], cancellationToken, "list Azure subscriptions");
        using var document = JsonDocument.Parse(result.StandardOutput);

        return document.RootElement
            .EnumerateArray()
            .Select(element => new SubscriptionInfo(
                GetString(element, "id") ?? string.Empty,
                GetString(element, "name") ?? string.Empty,
                GetBoolean(element, "isDefault")))
            .OrderByDescending(subscription => subscription.IsDefault)
            .ThenBy(subscription => subscription.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<ResourceGroupInfo>> GetResourceGroupsAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        var result = await RequireJsonAsync(["group", "list", "--subscription", subscriptionId], cancellationToken, "list resource groups");
        using var document = JsonDocument.Parse(result.StandardOutput);

        return document.RootElement
            .EnumerateArray()
            .Select(element => new ResourceGroupInfo(
                GetString(element, "name") ?? string.Empty,
                GetString(element, "location") ?? string.Empty))
            .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<CosmosAccountInfo>> GetCosmosAccountsAsync(
        string subscriptionId,
        string resourceGroup,
        CancellationToken cancellationToken)
    {
        var result = await RequireJsonAsync(
            ["cosmosdb", "list", "--subscription", subscriptionId, "--resource-group", resourceGroup],
            cancellationToken,
            "list Cosmos DB accounts");

        using var document = JsonDocument.Parse(result.StandardOutput);

        return document.RootElement
            .EnumerateArray()
            .Select(element => new CosmosAccountInfo(
                GetString(element, "id") ?? string.Empty,
                GetString(element, "name") ?? string.Empty,
                resourceGroup,
                GetString(element, "documentEndpoint") ?? string.Empty,
                GetString(element, "kind") ?? "GlobalDocumentDB",
                GetString(element, "location") ?? string.Empty))
            .OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<CosmosSqlDatabaseInfo>> GetSqlDatabasesAsync(
        string subscriptionId,
        string resourceGroup,
        string accountName,
        CancellationToken cancellationToken)
    {
        var result = await RequireJsonAsync(
            [
                "cosmosdb", "sql", "database", "list",
                "--subscription", subscriptionId,
                "--resource-group", resourceGroup,
                "--account-name", accountName,
            ],
            cancellationToken,
            "list Cosmos SQL databases");

        using var document = JsonDocument.Parse(result.StandardOutput);

        return document.RootElement
            .EnumerateArray()
            .Select(element => new CosmosSqlDatabaseInfo(
                GetString(element, "name") ?? string.Empty,
                accountName,
                resourceGroup))
            .OrderBy(database => database.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<CosmosContainerInfo>> GetSqlContainersAsync(
        string subscriptionId,
        string resourceGroup,
        string accountName,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var result = await RequireJsonAsync(
            [
                "cosmosdb", "sql", "container", "list",
                "--subscription", subscriptionId,
                "--resource-group", resourceGroup,
                "--account-name", accountName,
                "--database-name", databaseName,
            ],
            cancellationToken,
            "list Cosmos SQL containers");

        using var document = JsonDocument.Parse(result.StandardOutput);

        return document.RootElement
            .EnumerateArray()
            .Select(element =>
            {
                var resource = TryGetProperty(element, "resource");
                var partitionKeyPath = GetPartitionKeyPath(resource);
                var defaultTtl = GetInt32(resource, "defaultTtl");

                return new CosmosContainerInfo(
                    GetString(element, "name") ?? string.Empty,
                    databaseName,
                    accountName,
                    resourceGroup,
                    partitionKeyPath,
                    defaultTtl);
            })
            .OrderBy(container => container.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private async Task<AzCliCommandResult> RequireJsonAsync(
        IEnumerable<string> arguments,
        CancellationToken cancellationToken,
        string actionDescription)
    {
        var result = await _azCliRunner.RunJsonAsync(arguments, cancellationToken);
        if (result.IsSuccess)
        {
            return result;
        }

        throw new InvalidOperationException($"Azure CLI could not {actionDescription}. {result.StandardError}".Trim());
    }

    private static JsonElement? TryGetProperty(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) ? property : null;
    }

    private static string? GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) ? property.GetString() : null;
    }

    private static string? GetString(JsonElement? element, string name)
    {
        return element is { } value && value.TryGetProperty(name, out var property) ? property.GetString() : null;
    }

    private static bool GetBoolean(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var property) && property.ValueKind is JsonValueKind.True;
    }

    private static int? GetInt32(JsonElement? element, string name)
    {
        if (element is not { } value || !value.TryGetProperty(name, out var property))
        {
            return null;
        }

        return property.ValueKind is JsonValueKind.Number && property.TryGetInt32(out var number) ? number : null;
    }

    private static string GetPartitionKeyPath(JsonElement? resource)
    {
        if (resource is not { } resourceValue ||
            !resourceValue.TryGetProperty("partitionKey", out var partitionKey) ||
            !partitionKey.TryGetProperty("paths", out var paths) ||
            paths.ValueKind is not JsonValueKind.Array)
        {
            return string.Empty;
        }

        return paths.EnumerateArray().Select(path => path.GetString()).FirstOrDefault() ?? string.Empty;
    }
}