using Nerd.Cosmos.Core.Models;

namespace Nerd.Cosmos.Core.Execution;

public interface ICopyExecutor
{
    Task<CopyExecutionBatchResult> ExecuteAsync(CopyPlanBatch batch, CopyExecutionOptions options, CancellationToken cancellationToken, Action<CopyExecutionProgressUpdate>? onProgress = null);
}