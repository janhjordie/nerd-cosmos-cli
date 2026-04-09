using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Cli.Workflows;
using Nerd.Cosmos.Core.Execution;
using Nerd.Cosmos.Core.Models;
using Spectre.Console;
using System.CommandLine;
using System.CommandLine.Parsing;

namespace Nerd.Cosmos.Cli.Commands;

internal static class CopyCommandFactory
{
    public static Command Create(CopyPlanningWorkflow copyPlanningWorkflow, ICopyExecutor copyExecutor, IAnsiConsole console)
    {
        var copyCommand = new Command("copy", "Plan or execute Cosmos DB copy workflows.");
        copyCommand.Subcommands.Add(CreateGuidedCommand(copyPlanningWorkflow, copyExecutor, console));
        return copyCommand;
    }

    private static Command CreateGuidedCommand(CopyPlanningWorkflow copyPlanningWorkflow, ICopyExecutor copyExecutor, IAnsiConsole console)
    {
        var command = new Command("guided", "Walk through a source-to-target copy and generate a dry-run execution plan.");

        var subscriptionOption = new Option<string?>("--subscription") { Description = "Azure subscription id or name to preselect." };
        var sourceResourceGroupOption = new Option<string?>("--source-resource-group") { Description = "Source resource group name." };
        var sourceAccountOption = new Option<string?>("--source-account") { Description = "Source Cosmos DB account name." };
        var sourceDatabaseOption = new Option<string?>("--source-database") { Description = "Source Cosmos DB SQL database name." };
        var sourceContainerOption = new Option<string?>("--source-container") { Description = "Source Cosmos DB container name." };
        var targetResourceGroupOption = new Option<string?>("--target-resource-group") { Description = "Target resource group name." };
        var targetAccountOption = new Option<string?>("--target-account") { Description = "Target Cosmos DB account name." };
        var targetDatabaseOption = new Option<string?>("--target-database") { Description = "Target Cosmos DB SQL database name." };
        var targetContainerOption = new Option<string?>("--target-container") { Description = "Target Cosmos DB container name." };
        var scopeOption = new Option<string?>("--scope") { Description = "Copy scope: full, query, or partition-key." };
        var queryOption = new Option<string?>("--query") { Description = "SQL query used when scope is query." };
        var partitionKeyOption = new Option<string?>("--partition-key") { Description = "Partition key value used when scope is partition-key." };
        var allContainersOption = new Option<bool>("--all-containers") { Description = "Plan copy for all containers in the selected source database." };
        var containersOption = new Option<string?>("--containers") { Description = "Comma-separated source container names for multi-container planning." };
        var savePlanOption = new Option<string?>("--save-plan") { Description = "Optional path to write the generated plan JSON." };
        var executeOption = new Option<bool>("--execute") { Description = "Execute the copy after generating the plan." };
        var engineOption = new Option<string>("--engine")
        {
            Description = "Execution engine: auto, native-sdk, or dmt.",
            DefaultValueFactory = _ => "auto",
        };
        var continueOnErrorOption = new Option<bool>("--continue-on-error") { Description = "Continue running remaining container copies after an execution failure." };
        var dmtPathOption = new Option<string?>("--dmt-path") { Description = "Optional path to a specific dmt executable." };
        var createTargetOption = new Option<bool>("--create-target-if-missing")
        {
            Description = "Allow target container creation when the destination does not exist.",
            DefaultValueFactory = _ => true,
        };
        var outputOption = new Option<string>("--output")
        {
            Description = "Output format: table or json.",
            DefaultValueFactory = _ => "table",
        };

        command.Options.Add(subscriptionOption);
        command.Options.Add(sourceResourceGroupOption);
        command.Options.Add(sourceAccountOption);
        command.Options.Add(sourceDatabaseOption);
        command.Options.Add(sourceContainerOption);
        command.Options.Add(targetResourceGroupOption);
        command.Options.Add(targetAccountOption);
        command.Options.Add(targetDatabaseOption);
        command.Options.Add(targetContainerOption);
        command.Options.Add(scopeOption);
        command.Options.Add(queryOption);
        command.Options.Add(partitionKeyOption);
        command.Options.Add(allContainersOption);
        command.Options.Add(containersOption);
        command.Options.Add(savePlanOption);
        command.Options.Add(executeOption);
        command.Options.Add(engineOption);
        command.Options.Add(continueOnErrorOption);
        command.Options.Add(dmtPathOption);
        command.Options.Add(createTargetOption);
        command.Options.Add(outputOption);

        command.SetAction(async (ParseResult parseResult, CancellationToken cancellationToken) =>
        {
            var subscription = parseResult.GetValue(subscriptionOption);
            var sourceResourceGroup = parseResult.GetValue(sourceResourceGroupOption);
            var sourceAccount = parseResult.GetValue(sourceAccountOption);
            var sourceDatabase = parseResult.GetValue(sourceDatabaseOption);
            var sourceContainer = parseResult.GetValue(sourceContainerOption);
            var targetResourceGroup = parseResult.GetValue(targetResourceGroupOption);
            var targetAccount = parseResult.GetValue(targetAccountOption);
            var targetDatabase = parseResult.GetValue(targetDatabaseOption);
            var targetContainer = parseResult.GetValue(targetContainerOption);
            var scope = parseResult.GetValue(scopeOption);
            var query = parseResult.GetValue(queryOption);
            var partitionKey = parseResult.GetValue(partitionKeyOption);
            var allContainers = parseResult.GetValue(allContainersOption);
            var containers = parseResult.GetValue(containersOption);
            var savePlan = parseResult.GetValue(savePlanOption);
            var execute = parseResult.GetValue(executeOption);
            var engine = parseResult.GetValue(engineOption) ?? "auto";
            var continueOnError = parseResult.GetValue(continueOnErrorOption);
            var dmtPath = parseResult.GetValue(dmtPathOption);
            var createTargetIfMissing = parseResult.GetValue(createTargetOption);
            var output = parseResult.GetValue(outputOption) ?? "table";

            var options = new CopyPlanningOptions(
                subscription,
                sourceResourceGroup,
                sourceAccount,
                sourceDatabase,
                sourceContainer,
                targetResourceGroup,
                targetAccount,
                targetDatabase,
                targetContainer,
                scope,
                query,
                partitionKey,
                allContainers,
                CopyPlanningOptions.ParseContainers(containers),
                savePlan,
                createTargetIfMissing,
                output,
                InteractiveShell: false);

            var planning = await copyPlanningWorkflow.RunAsync(options, cancellationToken);
            var batch = planning.Batch;

            if (string.Equals(output, "json", StringComparison.OrdinalIgnoreCase))
            {
                if (!execute)
                {
                    ConsoleRenderers.WriteJson(console, batch);
                    return 0;
                }

                var execution = await copyExecutor.ExecuteAsync(
                    batch,
                    new CopyExecutionOptions(CopyExecutionOptionsParser.ParseEnginePreference(engine), continueOnError, dmtPath),
                    cancellationToken,
                    update => ConsoleRenderers.RenderExecutionProgress(console, update));

                ConsoleRenderers.WriteJson(console, execution);
                return 0;
            }

            if (batch.Plans.Count == 1)
            {
                ConsoleRenderers.RenderCopyPlan(console, batch.Plans[0]);
            }
            else
            {
                ConsoleRenderers.RenderCopyPlanBatch(console, batch);
            }

            if (!execute)
            {
                console.MarkupLine("Execution is optional. Re-run with [grey]--execute[/] to run the generated plan.");
                return 0;
            }

            var executionResult = await copyExecutor.ExecuteAsync(
                batch,
                new CopyExecutionOptions(CopyExecutionOptionsParser.ParseEnginePreference(engine), continueOnError, dmtPath),
                cancellationToken,
                update => ConsoleRenderers.RenderExecutionProgress(console, update));

            ConsoleRenderers.RenderExecutionBatch(console, executionResult);
            return 0;
        });

        return command;
    }
}