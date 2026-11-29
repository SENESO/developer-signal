using System.Text.Json;
using DeveloperSignal.Data;
using DurableExecution.Execution;
using DurableExecution.Sqlite;

namespace DeveloperSignal.Workflows;

// One engine host per workflow instance. The instance id is the run's tag:
// it names the history directory, the registry row, and the replay source.
public sealed class WorkflowRunner(RunRegistry runs, string historyRoot)
{
    public async Task<WorkflowRunOutcome> RunAsync(
        string definitionId,
        string instanceId,
        object? input,
        Func<WorkflowContext, Task<object?>> body)
    {
        runs.StartRun(instanceId, definitionId, JsonSerializer.Serialize(input), DateTimeOffset.UtcNow);
        string stateDir = Path.Combine(historyRoot, instanceId);
        var store = new SqliteHistoryStore(stateDir);
        using var host = new WorkflowHost(store, stateDir);
        try
        {
            var outcome = await host.RunAsync(definitionId, instanceId, input, body);
            runs.FinishRun(instanceId,
                outcome == WorkflowRunOutcome.Completed ? "Completed" : "AlreadyCompleted",
                null, DateTimeOffset.UtcNow);
            return outcome;
        }
        catch (Exception ex)
        {
            runs.FinishRun(instanceId, "Failed", $"{ex.GetType().Name}: {ex.Message}", DateTimeOffset.UtcNow);
            throw;
        }
    }
}
