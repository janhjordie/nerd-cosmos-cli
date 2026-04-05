using Nerd.Cosmos.Core.Models;
using Spectre.Console;
using System.Text.Json;

namespace Nerd.Cosmos.Cli.Presentation;

internal static class ConsoleRenderers
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static void WriteJson<T>(IAnsiConsole console, T value)
    {
        console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
    }

    public static void RenderStatus(IAnsiConsole console, AzContextStatus status)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.AddRow("Azure CLI installed", status.AzInstalled ? "yes" : "no");
        table.AddRow("Logged in", status.IsLoggedIn ? "yes" : "no");
        table.AddRow("Active subscription", status.ActiveSubscriptionName ?? "-");
        table.AddRow("Active subscription id", status.ActiveSubscriptionId ?? "-");
        table.AddRow("Notes", status.ErrorMessage ?? "-");
        console.Write(table);
    }

    public static void RenderSubscriptions(IAnsiConsole console, IReadOnlyList<SubscriptionInfo> subscriptions)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Name");
        table.AddColumn("Subscription Id");
        table.AddColumn("Default");

        foreach (var subscription in subscriptions)
        {
            table.AddRow(subscription.Name, subscription.Id, subscription.IsDefault ? "yes" : string.Empty);
        }

        console.Write(table);
    }

    public static void RenderResourceGroups(IAnsiConsole console, IReadOnlyList<ResourceGroupInfo> groups)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Resource group");
        table.AddColumn("Location");

        foreach (var group in groups)
        {
            table.AddRow(group.Name, group.Location);
        }

        console.Write(table);
    }

    public static void RenderAccounts(IAnsiConsole console, IReadOnlyList<CosmosAccountInfo> accounts)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Account");
        table.AddColumn("Kind");
        table.AddColumn("Location");
        table.AddColumn("Endpoint");

        foreach (var account in accounts)
        {
            table.AddRow(account.Name, account.Kind, account.Location, account.Endpoint);
        }

        console.Write(table);
    }

    public static void RenderDatabases(IAnsiConsole console, IReadOnlyList<CosmosSqlDatabaseInfo> databases)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Database");
        table.AddColumn("Account");
        table.AddColumn("Resource group");

        foreach (var database in databases)
        {
            table.AddRow(database.Name, database.AccountName, database.ResourceGroup);
        }

        console.Write(table);
    }

    public static void RenderContainers(IAnsiConsole console, IReadOnlyList<CosmosContainerInfo> containers)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Container");
        table.AddColumn("Partition key path");
        table.AddColumn("Default TTL");

        foreach (var container in containers)
        {
            table.AddRow(container.Name, container.PartitionKeyPath, container.DefaultTimeToLive?.ToString() ?? "-");
        }

        console.Write(table);
    }

    public static void RenderCopyPlan(IAnsiConsole console, CopyPlan plan)
    {
        var summary = new Table().RoundedBorder();
        summary.AddColumn("Field");
        summary.AddColumn("Value");
        summary.AddRow("Source", $"{plan.Request.Source.AccountName}/{plan.Request.Source.DatabaseName}/{plan.Request.Source.ContainerName}");
        summary.AddRow("Target", $"{plan.Request.Target.AccountName}/{plan.Request.Target.DatabaseName}/{plan.Request.Target.ContainerName}");
        summary.AddRow("Scope", plan.Request.Scope.Mode.ToString());
        summary.AddRow("Recommended engine", plan.RecommendedEngine.ToString());
        summary.AddRow("Can execute", plan.CanExecute ? "yes" : "no");
        summary.AddRow("Requires target provisioning", plan.RequiresTargetProvisioning ? "yes" : "no");
        summary.AddRow("Summary", plan.Summary);
        console.Write(summary);

        var issuesTable = new Table().RoundedBorder();
        issuesTable.AddColumn("Severity");
        issuesTable.AddColumn("Issue");

        foreach (var issue in plan.Issues)
        {
            var severity = issue.Severity switch
            {
                PlanIssueSeverity.Error => "error",
                PlanIssueSeverity.Warning => "warning",
                _ => "info",
            };

            issuesTable.AddRow(severity, issue.Message);
        }

        console.Write(issuesTable);
    }
}