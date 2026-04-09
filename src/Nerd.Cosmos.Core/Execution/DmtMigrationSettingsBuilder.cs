using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Core.Execution;

public static class DmtMigrationSettingsBuilder
{
    public static object Build(CopyPlan plan)
    {
        return new
        {
            Source = "Cosmos-nosql",
            Sink = "Cosmos-nosql",
            SourceSettings = new
            {
                UseRbacAuth = true,
                AccountEndpoint = plan.Request.Source.AccountEndpoint,
                Database = plan.Request.Source.DatabaseName,
                Container = plan.Request.Source.ContainerName,
                PartitionKeyValue = plan.Request.Scope.Mode == CopyScopeMode.PartitionKey ? plan.Request.Scope.PartitionKeyValue : null,
                Query = plan.Request.Scope.Mode == CopyScopeMode.Query ? plan.Request.Scope.QueryText : null,
                AllowBulkExecution = true,
                ConnectionMode = "Direct",
                EnableInteractiveCredentials = false,
            },
            SinkSettings = new
            {
                UseRbacAuth = true,
                AccountEndpoint = plan.Request.Target.AccountEndpoint,
                Database = plan.Request.Target.DatabaseName,
                Container = plan.Request.Target.ContainerName,
                PartitionKeyPath = plan.Request.TargetContainer?.PartitionKeyPath ?? plan.Request.SourceContainer.PartitionKeyPath,
                AllowBulkExecution = true,
                ConnectionMode = "Direct",
                WriteMode = "UpsertStream",
                EnableInteractiveCredentials = false,
            },
        };
    }
}