using Azure.Core;
using Azure.Identity;
using Microsoft.Azure.Cosmos;
using Nerd.Cosmos.Core.Models;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nerd.Cosmos.Core.Execution;

public sealed class CopyExecutor : ICopyExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private static readonly string[] SystemMetadataFields =
    [
        "_rid",
        "_self",
        "_etag",
        "_attachments",
        "_ts",
    ];

    private readonly ConcurrentDictionary<string, CosmosClient> _clientCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly TokenCredential _credential = new ChainedTokenCredential(
        new AzureCliCredential(),
        new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            ExcludeAzureCliCredential = true,
            ExcludeInteractiveBrowserCredential = true,
        }));

    public async Task<CopyExecutionBatchResult> ExecuteAsync(CopyPlanBatch batch, CopyExecutionOptions options, CancellationToken cancellationToken, Action<CopyExecutionProgressUpdate>? onProgress = null)
    {
        var results = new List<CopyExecutionPlanResult>();
        var messages = new List<string>();

        foreach (var plan in batch.Plans)
        {
            var engine = ResolveEngine(plan, options.EnginePreference);

            if (!plan.CanExecute)
            {
                onProgress?.Invoke(new CopyExecutionProgressUpdate(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    engine,
                    CopyExecutionProgressStage.Skipped,
                    "Plan contains blocking errors and was skipped."));

                results.Add(new CopyExecutionPlanResult(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    engine,
                    CopyExecutionStatus.Skipped,
                    0,
                    0,
                    "Plan contains blocking errors and was skipped.",
                    ["Review the plan issues before attempting execution."]));

                if (!options.ContinueOnError)
                {
                    messages.Add("Execution stopped because one or more plans could not be executed.");
                    break;
                }

                continue;
            }

            try
            {
                onProgress?.Invoke(new CopyExecutionProgressUpdate(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    engine,
                    CopyExecutionProgressStage.Starting,
                    $"Starting {engine} execution."));

                var result = engine switch
                {
                    MigrationEngineKind.NativeSdk => await ExecuteNativeAsync(plan, cancellationToken),
                    MigrationEngineKind.Dmt => await ExecuteDmtAsync(plan, options, cancellationToken),
                    _ => throw new InvalidOperationException($"Unsupported execution engine '{engine}'."),
                };

                results.Add(result);

                onProgress?.Invoke(new CopyExecutionProgressUpdate(
                    result.SourceContainerName,
                    result.TargetContainerName,
                    result.Engine,
                    result.Status == CopyExecutionStatus.Succeeded ? CopyExecutionProgressStage.Succeeded : CopyExecutionProgressStage.Failed,
                    result.Summary,
                    result.ArtifactPath));

                if (result.Status == CopyExecutionStatus.Failed && !options.ContinueOnError)
                {
                    messages.Add($"Execution stopped after failure in {plan.Request.Source.ContainerName}.");
                    break;
                }
            }
            catch (Exception exception)
            {
                onProgress?.Invoke(new CopyExecutionProgressUpdate(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    engine,
                    CopyExecutionProgressStage.Failed,
                    exception.Message));

                results.Add(new CopyExecutionPlanResult(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    engine,
                    CopyExecutionStatus.Failed,
                    0,
                    0,
                    "Execution failed before the copy could complete.",
                    [exception.Message]));

                if (!options.ContinueOnError)
                {
                    messages.Add($"Execution stopped after failure in {plan.Request.Source.ContainerName}.");
                    break;
                }
            }
        }

        if (messages.Count == 0)
        {
            messages.Add(results.All(item => item.Status == CopyExecutionStatus.Succeeded)
                ? "All selected copy plans completed successfully."
                : "One or more copy plans did not complete successfully.");
        }

        return new CopyExecutionBatchResult(
            options.EnginePreference,
            results,
            results.Count > 0 && results.All(item => item.Status == CopyExecutionStatus.Succeeded),
            results.Sum(item => item.ItemsRead),
            results.Sum(item => item.ItemsWritten),
            messages);
    }

    private async Task<CopyExecutionPlanResult> ExecuteNativeAsync(CopyPlan plan, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plan.Request.Source.AccountEndpoint) || string.IsNullOrWhiteSpace(plan.Request.Target.AccountEndpoint))
        {
            throw new InvalidOperationException("Source and target account endpoints are required for native execution.");
        }

        var sourceClient = GetClient(plan.Request.Source.AccountEndpoint);
        var targetClient = GetClient(plan.Request.Target.AccountEndpoint);

        var sourceContainer = sourceClient.GetContainer(plan.Request.Source.DatabaseName, plan.Request.Source.ContainerName);
        var targetContainer = await EnsureTargetContainerAsync(targetClient, sourceContainer, plan, cancellationToken);
        var queryIterator = CreateSourceIterator(sourceContainer, plan);

        var itemsRead = 0;
        var itemsWritten = 0;
        var messages = new List<string>();

        while (queryIterator.HasMoreResults)
        {
            using var response = await queryIterator.ReadNextAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new CopyExecutionPlanResult(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    MigrationEngineKind.NativeSdk,
                    CopyExecutionStatus.Failed,
                    itemsRead,
                    itemsWritten,
                    "Reading from the source container failed.",
                    [BuildFailureMessage("Source query failed", response)]);
            }

            using var responseDocument = await JsonDocument.ParseAsync(response.Content, cancellationToken: cancellationToken);
            if (!responseDocument.RootElement.TryGetProperty("Documents", out var documents) || documents.ValueKind is not JsonValueKind.Array)
            {
                continue;
            }

            var writes = new List<Task<(bool Success, string? Error)>>();

            foreach (var item in documents.EnumerateArray())
            {
                var document = JsonNode.Parse(item.GetRawText())?.AsObject();
                if (document is null)
                {
                    continue;
                }

                SanitizeDocument(document);
                var partitionKey = ResolvePartitionKey(document, plan.Request.SourceContainer.PartitionKeyPath);
                var payload = new MemoryStream(Encoding.UTF8.GetBytes(document.ToJsonString()));
                itemsRead++;
                writes.Add(UpsertAsync(targetContainer, payload, partitionKey, cancellationToken));
            }

            foreach (var write in await Task.WhenAll(writes))
            {
                if (write.Success)
                {
                    itemsWritten++;
                }
                else if (!string.IsNullOrWhiteSpace(write.Error))
                {
                    messages.Add(write.Error);
                }
            }

            if (messages.Count > 0)
            {
                return new CopyExecutionPlanResult(
                    plan.Request.Source.ContainerName,
                    plan.Request.Target.ContainerName,
                    MigrationEngineKind.NativeSdk,
                    CopyExecutionStatus.Failed,
                    itemsRead,
                    itemsWritten,
                    "Writing to the target container failed.",
                    messages);
            }
        }

        messages.Add($"Copied {itemsWritten} items using the native Cosmos SDK bulk path.");
        return new CopyExecutionPlanResult(
            plan.Request.Source.ContainerName,
            plan.Request.Target.ContainerName,
            MigrationEngineKind.NativeSdk,
            CopyExecutionStatus.Succeeded,
            itemsRead,
            itemsWritten,
            $"Copied {itemsWritten} items from {plan.Request.Source.ContainerName} to {plan.Request.Target.ContainerName}.",
            messages);
    }

    private async Task<CopyExecutionPlanResult> ExecuteDmtAsync(CopyPlan plan, CopyExecutionOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plan.Request.Source.AccountEndpoint) || string.IsNullOrWhiteSpace(plan.Request.Target.AccountEndpoint))
        {
            throw new InvalidOperationException("Source and target account endpoints are required for DMT execution.");
        }

        if (plan.RequiresTargetProvisioning)
        {
            return new CopyExecutionPlanResult(
                plan.Request.Source.ContainerName,
                plan.Request.Target.ContainerName,
                MigrationEngineKind.Dmt,
                CopyExecutionStatus.Failed,
                0,
                0,
                "DMT execution requires the destination database and container to already exist.",
                ["Use the native SDK engine for target creation or create the destination manually before running with DMT."]);
        }

        var settings = DmtMigrationSettingsBuilder.Build(plan);
        var settingsPath = Path.Combine(Path.GetTempPath(), $"nerd-cosmos-dmt-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(settings, JsonOptions), cancellationToken);

        var startInfo = new ProcessStartInfo
        {
            FileName = string.IsNullOrWhiteSpace(options.DmtPath) ? "dmt" : options.DmtPath,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };

        startInfo.ArgumentList.Add("--settings");
        startInfo.ArgumentList.Add(settingsPath);

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        var standardOutput = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var standardError = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        var messages = new List<string>();
        if (!string.IsNullOrWhiteSpace(standardOutput))
        {
            messages.Add(standardOutput.Trim());
        }

        if (!string.IsNullOrWhiteSpace(standardError))
        {
            messages.Add(standardError.Trim());
        }

        var status = process.ExitCode == 0 ? CopyExecutionStatus.Succeeded : CopyExecutionStatus.Failed;
        var summary = process.ExitCode == 0
            ? "DMT execution completed successfully."
            : $"DMT execution failed with exit code {process.ExitCode}.";

        return new CopyExecutionPlanResult(
            plan.Request.Source.ContainerName,
            plan.Request.Target.ContainerName,
            MigrationEngineKind.Dmt,
            status,
            0,
            0,
            summary,
            messages.Count == 0 ? [summary] : messages,
            settingsPath);
    }

    private CosmosClient GetClient(string endpoint)
    {
        return _clientCache.GetOrAdd(endpoint, key =>
        {
            var options = new CosmosClientOptions
            {
                AllowBulkExecution = true,
                ConnectionMode = ConnectionMode.Direct,
                MaxRetryAttemptsOnRateLimitedRequests = 9,
                MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(30),
            };

            return new CosmosClient(key, _credential, options);
        });
    }

    private static FeedIterator CreateSourceIterator(Container container, CopyPlan plan)
    {
        var requestOptions = new QueryRequestOptions
        {
            MaxItemCount = 100,
        };

        if (plan.Request.Scope.Mode == CopyScopeMode.PartitionKey && !string.IsNullOrWhiteSpace(plan.Request.Scope.PartitionKeyValue))
        {
            requestOptions.PartitionKey = new PartitionKey(plan.Request.Scope.PartitionKeyValue);
        }

        if (plan.Request.Scope.Mode == CopyScopeMode.Query && !string.IsNullOrWhiteSpace(plan.Request.Scope.QueryText))
        {
            return container.GetItemQueryStreamIterator(new QueryDefinition(plan.Request.Scope.QueryText), requestOptions: requestOptions);
        }

        return container.GetItemQueryStreamIterator(new QueryDefinition("SELECT * FROM c"), requestOptions: requestOptions);
    }

    private static async Task<(bool Success, string? Error)> UpsertAsync(Container targetContainer, Stream payload, PartitionKey partitionKey, CancellationToken cancellationToken)
    {
        using var response = await targetContainer.UpsertItemStreamAsync(payload, partitionKey, cancellationToken: cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return (true, null);
        }

        return (false, BuildFailureMessage("Target upsert failed", response));
    }

    private static async Task<Container> EnsureTargetContainerAsync(CosmosClient targetClient, Container sourceContainer, CopyPlan plan, CancellationToken cancellationToken)
    {
        var targetDatabase = await EnsureDatabaseAsync(targetClient, plan.Request.Target.DatabaseName, cancellationToken);
        var targetContainer = targetDatabase.GetContainer(plan.Request.Target.ContainerName);

        try
        {
            await targetContainer.ReadContainerAsync(cancellationToken: cancellationToken);
            return targetContainer;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound && plan.Request.CreateTargetIfMissing)
        {
            var sourceProperties = (await sourceContainer.ReadContainerAsync(cancellationToken: cancellationToken)).Resource;
            var containerProperties = new ContainerProperties(plan.Request.Target.ContainerName, sourceProperties.PartitionKeyPath)
            {
                DefaultTimeToLive = sourceProperties.DefaultTimeToLive,
                IndexingPolicy = sourceProperties.IndexingPolicy,
                UniqueKeyPolicy = sourceProperties.UniqueKeyPolicy,
            };

            try
            {
                var created = await targetDatabase.CreateContainerIfNotExistsAsync(containerProperties, cancellationToken: cancellationToken);
                return created.Container;
            }
            catch (CosmosException createException) when (createException.StatusCode == HttpStatusCode.BadRequest)
            {
                var created = await targetDatabase.CreateContainerIfNotExistsAsync(containerProperties, 400, cancellationToken: cancellationToken);
                return created.Container;
            }
        }
    }

    private static async Task<Database> EnsureDatabaseAsync(CosmosClient client, string databaseName, CancellationToken cancellationToken)
    {
        var database = client.GetDatabase(databaseName);

        try
        {
            await database.ReadAsync(cancellationToken: cancellationToken);
            return database;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            var response = await client.CreateDatabaseIfNotExistsAsync(databaseName, cancellationToken: cancellationToken);
            return response.Database;
        }
    }

    private static PartitionKey ResolvePartitionKey(JsonObject document, string partitionKeyPath)
    {
        var segments = partitionKeyPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        JsonNode? current = document;

        foreach (var segment in segments)
        {
            current = current?[segment];
            if (current is null)
            {
                throw new InvalidOperationException($"Partition key path '{partitionKeyPath}' could not be resolved from the source document.");
            }
        }

        if (current is JsonValue value)
        {
            if (value.TryGetValue<string>(out var stringValue))
            {
                return new PartitionKey(stringValue);
            }

            if (value.TryGetValue<bool>(out var boolValue))
            {
                return new PartitionKey(boolValue);
            }

            if (value.TryGetValue<double>(out var doubleValue))
            {
                return new PartitionKey(doubleValue);
            }
        }

        if (current is null)
        {
            return PartitionKey.Null;
        }

        return new PartitionKey(current.ToJsonString());
    }

    private static void SanitizeDocument(JsonObject document)
    {
        foreach (var field in SystemMetadataFields)
        {
            document.Remove(field);
        }
    }

    private static MigrationEngineKind ResolveEngine(CopyPlan plan, ExecutionEnginePreference preference)
    {
        return preference switch
        {
            ExecutionEnginePreference.NativeSdk => MigrationEngineKind.NativeSdk,
            ExecutionEnginePreference.Dmt => MigrationEngineKind.Dmt,
            _ => plan.RecommendedEngine,
        };
    }

    private static string BuildFailureMessage(string prefix, ResponseMessage response)
    {
        var diagnostics = response.Diagnostics?.ToString();
        return string.IsNullOrWhiteSpace(diagnostics)
            ? $"{prefix}: {(int)response.StatusCode} {response.StatusCode}."
            : $"{prefix}: {(int)response.StatusCode} {response.StatusCode}. Diagnostics: {diagnostics}";
    }
}