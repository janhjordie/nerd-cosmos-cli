namespace Nerd.Cosmos.Cli.Presentation;

internal sealed class AlternateScreenSession : IDisposable
{
    private const string EnterAlternateScreen = "\u001b[?1049h\u001b[?25l";
    private const string ExitAlternateScreen = "\u001b[?25h\u001b[?1049l";

    private readonly bool _enabled;
    private bool _disposed;

    private AlternateScreenSession(bool enabled)
    {
        _enabled = enabled;

        if (_enabled)
        {
            Console.Write(EnterAlternateScreen);
        }
    }

    public static AlternateScreenSession TryEnter(bool enabled)
    {
        if (!enabled || Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            return new AlternateScreenSession(false);
        }

        var term = Environment.GetEnvironmentVariable("TERM");
        if (string.IsNullOrWhiteSpace(term) || string.Equals(term, "dumb", StringComparison.OrdinalIgnoreCase))
        {
            return new AlternateScreenSession(false);
        }

        return new AlternateScreenSession(true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_enabled)
        {
            Console.Write(ExitAlternateScreen);
        }

        _disposed = true;
    }
}