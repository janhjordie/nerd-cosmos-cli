namespace Nerd.Cosmos.Core.Models;

public sealed record AzContextStatus(
    bool AzInstalled,
    bool IsLoggedIn,
    string? ActiveSubscriptionId,
    string? ActiveSubscriptionName,
    string? ErrorMessage);

public sealed record SubscriptionInfo(string Id, string Name, bool IsDefault);

public sealed record ResourceGroupInfo(string Name, string Location);

public sealed record CosmosAccountInfo(
    string Id,
    string Name,
    string ResourceGroup,
    string Endpoint,
    string Kind,
    string Location);

public sealed record CosmosSqlDatabaseInfo(string Name, string AccountName, string ResourceGroup);

public sealed record CosmosContainerInfo(
    string Name,
    string DatabaseName,
    string AccountName,
    string ResourceGroup,
    string PartitionKeyPath,
    int? DefaultTimeToLive,
    bool Exists = true);

public sealed record ContainerLocator(
    string SubscriptionId,
    string SubscriptionName,
    string ResourceGroup,
    string AccountName,
    string DatabaseName,
    string ContainerName,
    string? AccountEndpoint = null);

public enum CopyScopeMode
{
    Full,
    Query,
    PartitionKey,
}

public sealed record CopyScope(
    CopyScopeMode Mode,
    string? QueryText = null,
    string? PartitionKeyValue = null);

public enum MigrationEngineKind
{
    NativeSdk,
    Dmt,
}

public sealed record GuidedCopyRequest(
    ContainerLocator Source,
    ContainerLocator Target,
    CosmosContainerInfo SourceContainer,
    CosmosContainerInfo? TargetContainer,
    CopyScope Scope,
    bool CreateTargetIfMissing,
    string? Notes = null);

public enum PlanIssueSeverity
{
    Info,
    Warning,
    Error,
}

public sealed record PlanIssue(PlanIssueSeverity Severity, string Message);

public sealed record CopyPlan(
    GuidedCopyRequest Request,
    MigrationEngineKind RecommendedEngine,
    bool CanExecute,
    bool RequiresTargetProvisioning,
    bool HasDestructiveRisk,
    string Summary,
    IReadOnlyList<PlanIssue> Issues);

public enum ContainerSelectionMode
{
    Single,
    Multiple,
    All,
}

public sealed record CopyPlanBatch(
    ContainerSelectionMode SelectionMode,
    IReadOnlyList<CopyPlan> Plans,
    bool CanExecute,
    string Summary,
    IReadOnlyList<PlanIssue> Issues);

public sealed record ContainerMapping(string SourceContainerName, string TargetContainerName);

public enum ExecutionEnginePreference
{
    Auto,
    NativeSdk,
    Dmt,
}

public sealed record CopyExecutionOptions(
    ExecutionEnginePreference EnginePreference,
    bool ContinueOnError,
    string? DmtPath = null);

public enum CopyExecutionProgressStage
{
    Starting,
    Succeeded,
    Failed,
    Skipped,
}

public sealed record CopyExecutionProgressUpdate(
    string SourceContainerName,
    string TargetContainerName,
    MigrationEngineKind Engine,
    CopyExecutionProgressStage Stage,
    string Message,
    string? ArtifactPath = null);

public enum CopyExecutionStatus
{
    Succeeded,
    Failed,
    Skipped,
}

public sealed record CopyExecutionPlanResult(
    string SourceContainerName,
    string TargetContainerName,
    MigrationEngineKind Engine,
    CopyExecutionStatus Status,
    int ItemsRead,
    int ItemsWritten,
    string Summary,
    IReadOnlyList<string> Messages,
    string? ArtifactPath = null);

public sealed record CopyExecutionBatchResult(
    ExecutionEnginePreference RequestedEngine,
    IReadOnlyList<CopyExecutionPlanResult> Results,
    bool Succeeded,
    int TotalItemsRead,
    int TotalItemsWritten,
    IReadOnlyList<string> Messages);