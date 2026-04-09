using FluentAssertions;
using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Core.Models;
using Spectre.Console.Testing;

namespace Nerd.Cosmos.Tests.Cli;

public sealed class ConsoleRenderersTests
{
    [Fact]
    public void RenderExecutionBatch_ShouldIncludeArtifactPathsAndPerPlanDetails()
    {
        var console = new TestConsole();
        var batch = new CopyExecutionBatchResult(
            ExecutionEnginePreference.Dmt,
            [
                new CopyExecutionPlanResult(
                    "orders",
                    "orders-copy",
                    MigrationEngineKind.Dmt,
                    CopyExecutionStatus.Succeeded,
                    10,
                    10,
                    "DMT execution completed successfully.",
                    ["settings written", "copy completed"],
                    "/tmp/orders-dmt.json")
            ],
            true,
            10,
            10,
            ["All selected copy plans completed successfully."]);

        ConsoleRenderers.RenderExecutionBatch(console, batch);

        console.Output.Should().Contain("orders-copy");
        console.Output.Should().Contain("/tmp/orders-dmt.json");
        console.Output.Should().Contain("DMT execution completed successfully.");
    }

    [Fact]
    public void RenderExecutionProgress_ShouldIncludeStageEngineAndArtifactPath()
    {
        var console = new TestConsole();
        var update = new CopyExecutionProgressUpdate(
            "customers",
            "customers-copy",
            MigrationEngineKind.Dmt,
            CopyExecutionProgressStage.Succeeded,
            "Completed container copy.",
            "/tmp/customers-dmt.json");

        ConsoleRenderers.RenderExecutionProgress(console, update);

        console.Output.Should().Contain("Succeeded");
        console.Output.Should().Contain("customers-copy");
        console.Output.Should().Contain("Dmt");
        console.Output.Should().Contain("/tmp/customers-dmt.json");
    }
}