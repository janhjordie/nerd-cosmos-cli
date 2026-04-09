using Spectre.Console;

namespace Nerd.Cosmos.Cli.Presentation;

internal static class SelectionPrompts
{
    internal static string EscapeChoiceLabel(string value)
    {
        return Markup.Escape(value);
    }

    public static T Choose<T>(IAnsiConsole console, string title, IReadOnlyList<T> items, Func<T, string> label)
        where T : notnull
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException($"No options are available for '{title}'.");
        }

        return console.Prompt(
            new SelectionPrompt<T>()
                .Title(title)
                .UseConverter(item => EscapeChoiceLabel(label(item)))
                .AddChoices(items));
    }

    public static string AskRequired(IAnsiConsole console, string title, string? defaultValue = null)
    {
        var prompt = new TextPrompt<string>(title).Validate(value =>
            string.IsNullOrWhiteSpace(value)
                ? ValidationResult.Error("A value is required.")
                : ValidationResult.Success());

        if (!string.IsNullOrWhiteSpace(defaultValue))
        {
            prompt.DefaultValue(defaultValue);
        }

        return console.Prompt(prompt);
    }

    public static bool Confirm(IAnsiConsole console, string title, bool defaultValue)
    {
        return console.Prompt(new ConfirmationPrompt(title) { DefaultValue = defaultValue });
    }

    public static IReadOnlyList<T> ChooseMany<T>(IAnsiConsole console, string title, IReadOnlyList<T> items, Func<T, string> label)
        where T : notnull
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException($"No options are available for '{title}'.");
        }

        return console.Prompt(
            new MultiSelectionPrompt<T>()
                .Title(title)
                .UseConverter(item => EscapeChoiceLabel(label(item)))
                .InstructionsText("[grey](Press [blue]<space>[/] to toggle, [green]<enter>[/] to accept)[/]")
                .AddChoices(items));
    }

    public static string ChooseAction(IAnsiConsole console, string title, IReadOnlyList<(string Key, string Description)> actions)
    {
        if (actions.Count == 0)
        {
            throw new InvalidOperationException($"No options are available for '{title}'.");
        }

        return console.Prompt(
            new SelectionPrompt<(string Key, string Description)>()
                .Title(title)
                .UseConverter(item => $"[bold]{Markup.Escape(item.Key)}[/] [grey]- {Markup.Escape(item.Description)}[/]")
                .AddChoices(actions)).Key;
    }
}