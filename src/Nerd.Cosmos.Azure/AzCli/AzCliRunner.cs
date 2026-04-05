using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Nerd.Cosmos.Azure.AzCli;

public interface IAzCliRunner
{
    Task<AzCliCommandResult> RunAsync(IEnumerable<string> arguments, CancellationToken cancellationToken);

    Task<AzCliCommandResult> RunJsonAsync(IEnumerable<string> arguments, CancellationToken cancellationToken);
}

public sealed record AzCliCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool IsSuccess => ExitCode == 0;
}

public sealed class ProcessAzCliRunner : IAzCliRunner
{
    public Task<AzCliCommandResult> RunJsonAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var jsonArguments = arguments.Concat(["--output", "json", "--only-show-errors"]);
        return RunAsync(jsonArguments, cancellationToken);
    }

    public async Task<AzCliCommandResult> RunAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "az",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            await process.WaitForExitAsync(cancellationToken);

            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            return new AzCliCommandResult(process.ExitCode, stdout.Trim(), stderr.Trim());
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("Azure CLI executable 'az' was not found on this machine.", exception);
        }
    }
}