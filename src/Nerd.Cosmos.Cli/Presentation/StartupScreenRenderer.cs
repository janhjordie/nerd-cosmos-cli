using Nerd.Cosmos.Core.Models;
using Spectre.Console;
using System.Diagnostics;

namespace Nerd.Cosmos.Cli.Presentation;

internal static class StartupScreenRenderer
{
    public static void Render(
        IAnsiConsole console,
        AzContextStatus status,
        IReadOnlyList<(string Action, string Description, string Shortcut)> homeActions,
        int selectedIndex,
        string currentMode,
        string selectedSubscription,
        string lastAction,
        string? hintMessage = null,
        string? commandLineText = null,
        bool commandLineActive = false)
    {
        console.Clear();

        var headerGrid = new Grid();
        headerGrid.AddColumn(new GridColumn().NoWrap());
        headerGrid.AddColumn();
        headerGrid.AddRow(BuildBanner(), BuildMascot());
        headerGrid.AddRow(new Markup("[grey]Guided Azure Cosmos DB discovery, copy, and recovery workflows[/]"), new Text(string.Empty));

        console.Write(new Panel(headerGrid)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Grey))
            .Padding(1, 0));

        var statusList = new Rows(
            new Markup($"{BuildStatusToken(status.AzInstalled, "az", status.AzInstalled ? "ready" : "missing")}  {BuildStatusToken(status.IsLoggedIn, "login", status.IsLoggedIn ? status.ActiveSubscriptionName ?? "ready" : "run az login")}  {BuildStatusToken(IsCommandAvailable("dmt"), "dmt", IsCommandAvailable("dmt") ? "installed" : "missing")}"),
            new Markup($"[blue]●[/] {Markup.Escape(BuildWorkspaceSummary())}  [grey]> {Markup.Escape(hintMessage ?? "Use /, Enter, or the hotkeys below") }[/]"));

        console.Write(new Panel(statusList)
            .Header("[bold]Session[/]", Justify.Left)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Blue))
            .Padding(1, 0));

        RenderHomeMenu(console, homeActions, selectedIndex);
        RenderStatusBar(console, currentMode, selectedSubscription, lastAction);
        RenderFooter(console);
        RenderCommandLine(console, commandLineText, commandLineActive);
    }

    public static void RenderHelp(IAnsiConsole console)
    {
        var table = new Table().RoundedBorder();
        table.AddColumn("Action");
        table.AddColumn("What it does");
        table.AddRow("Copy data", "Guides you through source and destination resource selection, container mapping, and copy planning or execution.");
        table.AddRow("Discover resources", "Browse subscriptions, resource groups, accounts, databases, and containers.");
        table.AddRow("Session status", "Shows Azure login state, DMT availability, current workspace, and branch context.");
        table.AddRow("Command help", "Shows the underlying CLI commands if you prefer non-interactive usage.");
        console.Write(table);
    }

    public static void RenderHomeMenu(IAnsiConsole console, IReadOnlyList<(string Action, string Description, string Shortcut)> homeActions, int selectedIndex)
    {
        var menu = new Table().Border(TableBorder.None).Expand();
        menu.AddColumn(new TableColumn("Shortcut").NoWrap());
        menu.AddColumn(new TableColumn("Action").NoWrap());

        for (var index = 0; index < homeActions.Count; index++)
        {
            var action = homeActions[index];
            var isSelected = index == selectedIndex;

            menu.AddRow(
                isSelected ? $"[black on aqua]{Markup.Escape(action.Shortcut)}[/]" : $"[aqua]{Markup.Escape(action.Shortcut)}[/]",
                isSelected ? $"[black on aqua]> {Markup.Escape(action.Action)}[/]" : $"[bold]{Markup.Escape(action.Action)}[/]");
        }

        var content = new Rows(
            menu,
            new Markup($"[grey]{Markup.Escape(homeActions[selectedIndex].Description)}[/]"));

        console.Write(new Panel(content)
            .Header("[bold]Home[/]", Justify.Left)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Green))
            .Padding(1, 0));
    }

    public static void RenderStatusBar(IAnsiConsole console, string currentMode, string selectedSubscription, string lastAction)
    {
        var statusBar = new Table().Border(TableBorder.None).Expand();
        statusBar.AddColumn(new TableColumn("Mode").LeftAligned());
        statusBar.AddColumn(new TableColumn("Subscription").LeftAligned());
        statusBar.AddColumn(new TableColumn("LastAction").LeftAligned());
        statusBar.AddRow(
            $"[bold]Mode:[/] {Markup.Escape(currentMode)}",
            $"[bold]Subscription:[/] {Markup.Escape(selectedSubscription)}",
            $"[bold]Last action:[/] {Markup.Escape(lastAction)}");

        console.Write(new Panel(statusBar)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Yellow))
            .Padding(0, 0));
    }

    public static void RenderFooter(IAnsiConsole console)
    {
        var footer = new Table().Border(TableBorder.None).Expand();
        footer.AddColumn(new TableColumn("Left").LeftAligned());
        footer.AddRow(
            "[bold]↑↓[/] Move  [bold]Enter[/] Run  [bold]/[/] Command  [bold]C[/] Copy  [bold]D[/] Discover  [bold]S[/] Status  [bold]?[/] Help  [bold]Q[/] Exit  [bold]Esc[/] Refresh");
        console.Write(new Panel(footer)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Grey))
            .Padding(0, 0));
    }

    public static void RenderCommandLine(IAnsiConsole console, string? commandLineText, bool commandLineActive)
    {
        var content = commandLineActive
            ? $"[bold]>[/] {Markup.Escape(commandLineText ?? string.Empty)}"
            : "[grey]> Press / to enter a command[/]";

        console.Write(new Panel(new Markup(content))
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(commandLineActive ? Color.Aqua : Color.Grey))
            .Padding(1, 0));
    }

    private static Grid BuildBanner()
    {
        var grid = new Grid();
        grid.AddColumn(new GridColumn().NoWrap());
        grid.AddRow(new Markup("[grey]Welcome to[/] [bold]Nerd Cosmos CLI[/]"));
        grid.AddRow(new Text("COSMOS", new Style(Color.Aqua, decoration: Decoration.Bold)));
        return grid;
    }

    private static Align BuildMascot()
    {
        var art = string.Join(Environment.NewLine,
        [
            "[orchid1]   .----.   [/]",
            "[aqua]    o  o     [/]",
            "[orchid1]   '----'   [/]",
        ]);

        return Align.Right(new Markup(art));
    }

    private static string BuildStatusToken(bool ok, string label, string value)
    {
        var indicator = ok ? "[green]●[/]" : "[yellow]●[/]";
        return $"{indicator} {Markup.Escape(label)} [bold]{Markup.Escape(value)}[/]";
    }

    private static string BuildWorkspaceSummary()
    {
        var cwd = Directory.GetCurrentDirectory();
        var branch = TryGetGitBranch(cwd);
        var folder = Path.GetFileName(cwd.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return branch is null ? folder : $"{folder} [{branch}]";
    }

    private static bool IsCommandAvailable(string commandName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fullPath = Path.Combine(directory, commandName);
            if (File.Exists(fullPath))
            {
                return true;
            }
        }

        return false;
    }

    private static string? TryGetGitBranch(string workingDirectory)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "git",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            startInfo.ArgumentList.Add("branch");
            startInfo.ArgumentList.Add("--show-current");

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();

            return process.ExitCode == 0 && !string.IsNullOrWhiteSpace(output)
                ? output
                : null;
        }
        catch
        {
            return null;
        }
    }
}