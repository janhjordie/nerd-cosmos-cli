using Nerd.Cosmos.Cli.Presentation;
using Nerd.Cosmos.Cli.Commands;
using Nerd.Cosmos.Core.Abstractions;
using Nerd.Cosmos.Core.Execution;
using Nerd.Cosmos.Core.Models;
using Spectre.Console;

namespace Nerd.Cosmos.Cli.Workflows;

internal sealed class InteractiveApp(
    IAnsiConsole console,
    IAzureDiscoveryService discoveryService,
    CopyPlanningWorkflow copyPlanningWorkflow,
    ICopyExecutor copyExecutor,
    bool useAlternateScreen)
{
    private static readonly (string Action, string Description, string Shortcut)[] HomeActions =
    [
        ("Copy data", "Guided copy or migration flow for one or more containers", "C"),
        ("Discover resources", "Browse subscriptions, groups, accounts, databases, and containers", "D"),
        ("Session status", "Show Azure context and local environment details", "S"),
        ("Help", "Show interactive guidance and command examples", "?"),
        ("Exit", "Close the CLI", "Q"),
    ];

    private readonly IAnsiConsole _console = console;
    private readonly IAzureDiscoveryService _discoveryService = discoveryService;
    private readonly CopyPlanningWorkflow _copyPlanningWorkflow = copyPlanningWorkflow;
    private readonly ICopyExecutor _copyExecutor = copyExecutor;
    private readonly bool _useAlternateScreen = useAlternateScreen;
    private int _selectedHomeIndex;
    private string _currentMode = "Home";
    private string _selectedSubscriptionLabel = "-";
    private string _lastAction = "Startup";
    private string? _hintMessage;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var status = await _console.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync("Checking Azure CLI context...", async _ => await _discoveryService.GetContextStatusAsync(cancellationToken));

        _selectedSubscriptionLabel = status.ActiveSubscriptionName ?? "-";

        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            StartupScreenRenderer.Render(_console, status, HomeActions, _selectedHomeIndex, _currentMode, _selectedSubscriptionLabel, _lastAction);
            _console.MarkupLine("[yellow]Interactive mode requires a TTY terminal. Use explicit commands when running non-interactively.[/]");
            RenderCommandExamples();
            return 0;
        }

        using var screenSession = AlternateScreenSession.TryEnter(_useAlternateScreen);

        while (true)
        {
            _currentMode = "Home";
            StartupScreenRenderer.Render(_console, status, HomeActions, _selectedHomeIndex, _currentMode, _selectedSubscriptionLabel, _lastAction, _hintMessage);
            _hintMessage = null;

            if (!status.AzInstalled)
            {
                _console.MarkupLine("[red]Azure CLI is not installed.[/]");
                _console.MarkupLine("Install it with Homebrew: [grey]brew install azure-cli[/]");
                return 1;
            }

            if (!status.IsLoggedIn)
            {
                _console.MarkupLine("[yellow]Azure CLI is installed but not logged in.[/]");
                _console.MarkupLine("Run [grey]az login[/] and start the CLI again.");
                return 1;
            }

            var action = PromptHomeAction(status);

            if (action == "Refresh")
            {
                _lastAction = "Refreshed home screen";
                continue;
            }

            if (action == "Exit")
            {
                _console.MarkupLine("Exiting.");
                return 0;
            }

            try
            {
                await ExecuteActionAsync(action, status, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                _lastAction = "Operation blocked";
                _hintMessage = exception.Message;
                RenderError(exception.Message);
                Pause();
            }
            catch (Exception exception)
            {
                _lastAction = "Operation failed";
                _hintMessage = "Unexpected error";
                RenderError(exception.Message);
                Pause();
            }
        }
    }

    private async Task ExecuteActionAsync(string action, AzContextStatus status, CancellationToken cancellationToken)
    {
        switch (action)
        {
            case "Copy data":
            {
                _currentMode = "Copy";
                _lastAction = "Opened guided copy workflow";

                var planning = await _copyPlanningWorkflow.RunAsync(
                    new CopyPlanningOptions(
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false,
                        [],
                        null,
                        true,
                        "table",
                        true),
                    cancellationToken);

                _selectedSubscriptionLabel = planning.Subscription.Name;
                var batch = planning.Batch;

                if (batch.Plans.Count == 1)
                {
                    ConsoleRenderers.RenderCopyPlan(_console, batch.Plans[0]);
                }
                else
                {
                    ConsoleRenderers.RenderCopyPlanBatch(_console, batch);
                }

                _lastAction = $"Planned {batch.Plans.Count} container copy operation(s)";

                if (SelectionPrompts.Confirm(_console, "Execute this copy plan now?", false))
                {
                    var executionOptions = PromptExecutionOptions();
                    if (executionOptions is null)
                    {
                        _lastAction = "Cancelled live execution";
                        Pause();
                        break;
                    }

                    var execution = await _copyExecutor.ExecuteAsync(
                        batch,
                        executionOptions,
                        cancellationToken,
                        update => ConsoleRenderers.RenderExecutionProgress(_console, update));

                    ConsoleRenderers.RenderExecutionBatch(_console, execution);
                    _lastAction = execution.Succeeded
                        ? $"Executed {execution.Results.Count} copy plan(s)"
                        : "Copy execution completed with failures";
                }

                Pause();
                break;
            }
            case "Discover resources":
                _currentMode = "Discover";
                _lastAction = "Opened discovery workflow";
                await ShowDiscoveryGuideAsync(cancellationToken);
                Pause();
                break;
            case "Session status":
                _currentMode = "Status";
                _lastAction = "Viewed session status";
                ConsoleRenderers.RenderStatus(_console, status);
                Pause();
                break;
            case "Help":
                _currentMode = "Help";
                _lastAction = "Viewed quick help";
                StartupScreenRenderer.Render(_console, status, HomeActions, _selectedHomeIndex, _currentMode, _selectedSubscriptionLabel, _lastAction, "Quick help");
                StartupScreenRenderer.RenderHelp(_console);
                RenderCommandExamples();
                Pause();
                break;
            case "Command palette":
            {
                _currentMode = "Palette";
                var paletteAction = SelectionPrompts.ChooseAction(
                    _console,
                    "[bold]Command palette[/]",
                    [
                        ("Copy data", "Guided copy or migration flow for one or more containers"),
                        ("Discover resources", "Browse subscriptions, groups, accounts, databases, and containers"),
                        ("Session status", "Show Azure context and local environment details"),
                        ("Help", "Show interactive guidance and command examples"),
                        ("Exit", "Close the CLI"),
                    ]);

                if (paletteAction == "Exit")
                {
                    _console.MarkupLine("Exiting.");
                    Environment.Exit(0);
                }

                _lastAction = $"Ran palette action {paletteAction}";
                await ExecuteActionAsync(paletteAction, status, cancellationToken);
                break;
            }
        }
    }

    private string PromptHomeAction(AzContextStatus status)
    {
        while (true)
        {
            var key = Console.ReadKey(intercept: true);

            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    _selectedHomeIndex = (_selectedHomeIndex - 1 + HomeActions.Length) % HomeActions.Length;
                    _lastAction = $"Selected {HomeActions[_selectedHomeIndex].Action}";
                    return "Refresh";
                case ConsoleKey.DownArrow:
                    _selectedHomeIndex = (_selectedHomeIndex + 1) % HomeActions.Length;
                    _lastAction = $"Selected {HomeActions[_selectedHomeIndex].Action}";
                    return "Refresh";
                case ConsoleKey.Enter:
                    return HomeActions[_selectedHomeIndex].Action;
                case ConsoleKey.Escape:
                    return "Refresh";
                case ConsoleKey.F1:
                    return "Help";
            }

            switch (key.KeyChar)
            {
                case '?':
                    return "Help";
                case '/':
                    return PromptSlashCommand(status);
                case 'p':
                case 'P':
                    return "Command palette";
                case 'c':
                case 'C':
                    return "Copy data";
                case 'd':
                case 'D':
                    return "Discover resources";
                case 's':
                case 'S':
                    return "Session status";
                case 'q':
                case 'Q':
                    return "Exit";
            }
        }
    }

    private string PromptSlashCommand(AzContextStatus status)
    {
        _currentMode = "Command";

        var buffer = "/";

        while (true)
        {
            StartupScreenRenderer.Render(
                _console,
                BuildShellStatus(status),
                HomeActions,
                _selectedHomeIndex,
                _currentMode,
                _selectedSubscriptionLabel,
                _lastAction,
                "Slash command mode",
                buffer,
                true);

            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    goto parse;
                case ConsoleKey.Escape:
                    _lastAction = "Cancelled slash command";
                    return "Refresh";
                case ConsoleKey.Backspace:
                    if (buffer.Length > 1)
                    {
                        buffer = buffer[..^1];
                    }
                    continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                buffer += key.KeyChar;
            }
        }

    parse:
        var normalized = buffer.Trim();
        if (!normalized.StartsWith('/'))
        {
            normalized = "/" + normalized;
        }

        var action = normalized.ToLowerInvariant() switch
        {
            "/copy" or "/copy guided" => "Copy data",
            "/discover" or "/resources" or "/browse" => "Discover resources",
            "/status" or "/session" => "Session status",
            "/help" or "/?" => "Help",
            "/palette" => "Command palette",
            "/home" or "/refresh" => "Refresh",
            "/exit" or "/quit" or "/q" => "Exit",
            _ => string.Empty,
        };

        if (string.IsNullOrWhiteSpace(action))
        {
            _hintMessage = $"Unknown slash command '{normalized}'. Try /help, /copy, /discover, /status, /palette, or /exit.";
            _lastAction = $"Unknown command {normalized}";
            return "Refresh";
        }

        _lastAction = $"Slash command {normalized}";
        return action;
    }

    private CopyExecutionOptions? PromptExecutionOptions()
    {
        var engineKey = SelectionPrompts.ChooseAction(
            _console,
            "[bold]Select execution engine[/]",
            [
                ("auto", "Use the planner's recommended engine per container"),
                ("native-sdk", "Use the Cosmos SDK bulk path and create missing targets when allowed"),
                ("dmt", "Use the DMT companion binary and emit settings artifacts per container")
            ]);

        var enginePreference = CopyExecutionOptionsParser.ParseEnginePreference(engineKey);
        var continueOnError = SelectionPrompts.Confirm(_console, "Continue with remaining containers if one execution fails?", false);
        string? dmtPath = null;

        if (enginePreference == ExecutionEnginePreference.Dmt)
        {
            dmtPath = SelectionPrompts.AskRequired(_console, "DMT executable path", "dmt");
        }

        var engineLabel = enginePreference switch
        {
            ExecutionEnginePreference.NativeSdk => "native-sdk",
            ExecutionEnginePreference.Dmt => "dmt",
            _ => "auto",
        };

        var confirmed = SelectionPrompts.Confirm(
            _console,
            $"Run live copy now using '{engineLabel}' and {(continueOnError ? "continue after failures" : "stop on first failure")}?",
            false);

        return confirmed
            ? new CopyExecutionOptions(enginePreference, continueOnError, dmtPath)
            : null;
    }

    private AzContextStatus BuildShellStatus(AzContextStatus status)
    {
        return string.IsNullOrWhiteSpace(_selectedSubscriptionLabel) || _selectedSubscriptionLabel == "-"
            ? status
            : status with { ActiveSubscriptionName = _selectedSubscriptionLabel };
    }

    private async Task ShowDiscoveryGuideAsync(CancellationToken cancellationToken)
    {
        var subscriptions = await _discoveryService.GetSubscriptionsAsync(cancellationToken);
        if (subscriptions.Count == 0)
        {
            _console.MarkupLine("[yellow]No Azure subscriptions were returned by the current Azure CLI context.[/]");
            return;
        }

        ConsoleRenderers.RenderSubscriptions(_console, subscriptions);

        var selectedSubscription = SelectionPrompts.Choose(
            _console,
            "Inspect which subscription?",
            subscriptions,
            item => item.Name + " [" + item.Id + "]");

        _selectedSubscriptionLabel = selectedSubscription.Name;
        _lastAction = $"Selected subscription {selectedSubscription.Name}";

        var groups = await _discoveryService.GetResourceGroupsAsync(selectedSubscription.Id, cancellationToken);
        if (groups.Count == 0)
        {
            _console.MarkupLine($"[yellow]No resource groups were found in subscription '{Markup.Escape(selectedSubscription.Name)}'.[/]");
            return;
        }

        ConsoleRenderers.RenderResourceGroups(_console, groups);

        var selectedGroup = SelectionPrompts.Choose(
            _console,
            "Inspect which resource group?",
            groups,
            item => item.Name);

        var accounts = await _discoveryService.GetCosmosAccountsAsync(selectedSubscription.Id, selectedGroup.Name, cancellationToken);
        ConsoleRenderers.RenderAccounts(_console, accounts);

        if (accounts.Count == 0)
        {
            _console.MarkupLine("[yellow]No Cosmos DB accounts were found in that resource group.[/]");
            return;
        }

        var selectedAccount = SelectionPrompts.Choose(
            _console,
            "Inspect which Cosmos DB account?",
            accounts,
            item => item.Name);

        var databases = await _discoveryService.GetSqlDatabasesAsync(selectedSubscription.Id, selectedGroup.Name, selectedAccount.Name, cancellationToken);
        ConsoleRenderers.RenderDatabases(_console, databases);

        if (databases.Count == 0)
        {
            _console.MarkupLine("[yellow]No SQL databases were found in that Cosmos account.[/]");
            return;
        }

        var selectedDatabase = SelectionPrompts.Choose(
            _console,
            "Inspect which SQL database?",
            databases,
            item => item.Name);

        var containers = await _discoveryService.GetSqlContainersAsync(selectedSubscription.Id, selectedGroup.Name, selectedAccount.Name, selectedDatabase.Name, cancellationToken);
        if (containers.Count == 0)
        {
            _console.MarkupLine("[yellow]No containers were found in that SQL database.[/]");
            return;
        }

        ConsoleRenderers.RenderContainers(_console, containers);
    }

    private void RenderError(string message)
    {
        _console.Write(new Panel(new Markup($"[red]{Markup.Escape(message)}[/]"))
            .Header("[bold]Error[/]", Justify.Left)
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Red))
            .Padding(1, 0));
    }

    private void RenderCommandExamples()
    {
        var examples = new Table().RoundedBorder();
        examples.AddColumn("Command");
        examples.AddColumn("Purpose");
        examples.AddRow("cosmos", "Launch the interactive guided shell");
        examples.AddRow("cosmos discover status --output json", "Inspect Azure CLI auth and current subscription");
        examples.AddRow("cosmos copy guided --all-containers", "Guide a copy plan for all containers in a source database");
        examples.AddRow("cosmos copy guided --containers orders,customers", "Guide a copy plan for selected containers only");
        _console.Write(examples);
    }

    private void Pause()
    {
        _console.MarkupLine("[grey]Press enter to return to the home screen.[/]");
        Console.ReadLine();
    }
}