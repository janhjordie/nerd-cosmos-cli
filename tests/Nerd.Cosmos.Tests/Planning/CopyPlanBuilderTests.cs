using FluentAssertions;
using Nerd.Cosmos.Core.Models;
using Nerd.Cosmos.Core.Planning;

namespace Nerd.Cosmos.Tests.Planning;

public sealed class CopyPlanBuilderTests
{
    private readonly CopyPlanBuilder _builder = new();

    [Fact]
    public void Build_ShouldBlockWhenSourceAndTargetAreSameContainer()
    {
        var source = new ContainerLocator("sub", "Sub", "rg", "acct", "db", "items");
        var request = new GuidedCopyRequest(
            source,
            source,
            new CosmosContainerInfo("items", "db", "acct", "rg", "/tenantId", null),
            new CosmosContainerInfo("items", "db", "acct", "rg", "/tenantId", null),
            new CopyScope(CopyScopeMode.Full),
            CreateTargetIfMissing: false);

        var plan = _builder.Build(request);

        plan.CanExecute.Should().BeFalse();
        plan.Issues.Should().Contain(issue => issue.Severity == PlanIssueSeverity.Error && issue.Message.Contains("same container"));
    }

    [Fact]
    public void Build_ShouldRequireProvisioningWhenTargetContainerIsMissing()
    {
        var request = new GuidedCopyRequest(
            new ContainerLocator("sub", "Sub", "rg-prod", "acct-prod", "db", "items"),
            new ContainerLocator("sub", "Sub", "rg-test", "acct-test", "db", "items-copy"),
            new CosmosContainerInfo("items", "db", "acct-prod", "rg-prod", "/tenantId", null),
            null,
            new CopyScope(CopyScopeMode.Query, "SELECT * FROM c WHERE c.type = 'tenant'"),
            CreateTargetIfMissing: true);

        var plan = _builder.Build(request);

        plan.CanExecute.Should().BeTrue();
        plan.RequiresTargetProvisioning.Should().BeTrue();
        plan.Issues.Should().Contain(issue => issue.Severity == PlanIssueSeverity.Warning && issue.Message.Contains("created"));
    }

    [Fact]
    public void Build_ShouldBlockWhenPartitionKeysDoNotMatch()
    {
        var request = new GuidedCopyRequest(
            new ContainerLocator("sub", "Sub", "rg-prod", "acct-prod", "db", "items"),
            new ContainerLocator("sub", "Sub", "rg-test", "acct-test", "db", "items"),
            new CosmosContainerInfo("items", "db", "acct-prod", "rg-prod", "/tenantId", null),
            new CosmosContainerInfo("items", "db", "acct-test", "rg-test", "/id", null),
            new CopyScope(CopyScopeMode.PartitionKey, PartitionKeyValue: "tenant-42"),
            CreateTargetIfMissing: false);

        var plan = _builder.Build(request);

        plan.CanExecute.Should().BeFalse();
        plan.Issues.Should().Contain(issue => issue.Severity == PlanIssueSeverity.Error && issue.Message.Contains("partition key path"));
    }
}