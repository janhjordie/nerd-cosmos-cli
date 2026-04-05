using Spectre.Console;

namespace Nerd.Cosmos.Cli.Presentation;

internal static class SelectionPrompts
{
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
                .UseConverter(label)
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
}