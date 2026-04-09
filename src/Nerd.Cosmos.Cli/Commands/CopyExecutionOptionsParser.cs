using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Cli.Commands;

internal static class CopyExecutionOptionsParser
{
    public static ExecutionEnginePreference ParseEnginePreference(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "auto" => ExecutionEnginePreference.Auto,
            "native-sdk" or "native" or "sdk" => ExecutionEnginePreference.NativeSdk,
            "dmt" => ExecutionEnginePreference.Dmt,
            _ => throw new InvalidOperationException("Engine must be one of: auto, native-sdk, dmt."),
        };
    }
}