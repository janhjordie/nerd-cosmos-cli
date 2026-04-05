using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Core.Planning;

public interface ICopyPlanBuilder
{
    CopyPlan Build(GuidedCopyRequest request);
}

public sealed class CopyPlanBuilder : ICopyPlanBuilder
{
    public CopyPlan Build(GuidedCopyRequest request)
    {
        var issues = new List<PlanIssue>();
        var requiresTargetProvisioning = request.TargetContainer is null;
        var hasDestructiveRisk = false;

        if (string.IsNullOrWhiteSpace(request.SourceContainer.PartitionKeyPath))
        {
            issues.Add(new PlanIssue(PlanIssueSeverity.Error, "Source container partition key path could not be resolved."));
        }

        if (request.TargetContainer is not null &&
            !string.Equals(request.SourceContainer.PartitionKeyPath, request.TargetContainer.PartitionKeyPath, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new PlanIssue(
                PlanIssueSeverity.Error,
                $"Target container partition key path '{request.TargetContainer.PartitionKeyPath}' does not match source '{request.SourceContainer.PartitionKeyPath}'."));
        }

        if (SameContainer(request.Source, request.Target))
        {
            hasDestructiveRisk = true;
            issues.Add(new PlanIssue(
                PlanIssueSeverity.Error,
                "Source and target resolve to the same container. Copy execution is blocked."));
        }

        if (requiresTargetProvisioning)
        {
            if (request.CreateTargetIfMissing)
            {
                issues.Add(new PlanIssue(
                    PlanIssueSeverity.Warning,
                    "Target container does not exist and will need to be created from the source metadata before execution."));
            }
            else
            {
                issues.Add(new PlanIssue(
                    PlanIssueSeverity.Error,
                    "Target container does not exist and target creation is disabled."));
            }
        }
        else
        {
            issues.Add(new PlanIssue(
                PlanIssueSeverity.Info,
                "Target container already exists. Current v1 planning assumes non-destructive item copy into the destination."));
        }

        switch (request.Scope.Mode)
        {
            case CopyScopeMode.Full:
                issues.Add(new PlanIssue(PlanIssueSeverity.Info, "Full container copy selected."));
                break;
            case CopyScopeMode.Query when string.IsNullOrWhiteSpace(request.Scope.QueryText):
                issues.Add(new PlanIssue(PlanIssueSeverity.Error, "Query copy mode requires a SQL query."));
                break;
            case CopyScopeMode.Query:
                issues.Add(new PlanIssue(PlanIssueSeverity.Info, "Query-filtered copy selected."));
                break;
            case CopyScopeMode.PartitionKey when string.IsNullOrWhiteSpace(request.Scope.PartitionKeyValue):
                issues.Add(new PlanIssue(PlanIssueSeverity.Error, "Partition-key copy mode requires a partition key value."));
                break;
            case CopyScopeMode.PartitionKey:
                issues.Add(new PlanIssue(PlanIssueSeverity.Info, "Partition-key filtered copy selected."));
                break;
        }

        var canExecute = issues.All(issue => issue.Severity is not PlanIssueSeverity.Error);
        var summary = BuildSummary(request, requiresTargetProvisioning);

        return new CopyPlan(
            request,
            MigrationEngineKind.NativeSdk,
            canExecute,
            requiresTargetProvisioning,
            hasDestructiveRisk,
            summary,
            issues);
    }

    private static string BuildSummary(GuidedCopyRequest request, bool requiresTargetProvisioning)
    {
        var scopeSummary = request.Scope.Mode switch
        {
            CopyScopeMode.Full => "full copy",
            CopyScopeMode.Query => "query-filtered copy",
            CopyScopeMode.PartitionKey => "partition-key filtered copy",
            _ => "copy",
        };

        var provisioningSummary = requiresTargetProvisioning
            ? "Target container creation is required."
            : "Target container already exists.";

        return $"Planned {scopeSummary} from {request.Source.AccountName}/{request.Source.DatabaseName}/{request.Source.ContainerName} " +
               $"to {request.Target.AccountName}/{request.Target.DatabaseName}/{request.Target.ContainerName}. {provisioningSummary}";
    }

    private static bool SameContainer(ContainerLocator source, ContainerLocator target)
    {
        return string.Equals(source.SubscriptionId, target.SubscriptionId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(source.ResourceGroup, target.ResourceGroup, StringComparison.OrdinalIgnoreCase)
            && string.Equals(source.AccountName, target.AccountName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(source.DatabaseName, target.DatabaseName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(source.ContainerName, target.ContainerName, StringComparison.OrdinalIgnoreCase);
    }
}