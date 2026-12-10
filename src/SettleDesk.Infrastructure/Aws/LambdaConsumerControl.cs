using Amazon.Lambda;
using Amazon.Lambda.Model;
using SettleDesk.Application.Operations;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// Pauses and resumes the event source mapping that feeds a worker function. A paused mapping
/// leaves messages in the queue untouched: no delivery is used up, which is why the backlog is
/// practised this way and not by making the function fail.
/// </summary>
internal sealed class LambdaConsumerControl(IAmazonLambda lambda, AwsOptions options) : IConsumerControl
{
    public async Task<IReadOnlyList<ConsumerState>> GetAsync(CancellationToken cancellationToken)
    {
        var states = new List<ConsumerState>();
        foreach (var queue in Enum.GetValues<PipelineQueue>())
        {
            var mappings = await ListAsync(queue, cancellationToken);
            states.Add(mappings.Count == 0
                ? new ConsumerState(queue, false, "Missing")
                : new ConsumerState(queue, mappings.All(IsEnabled), string.Join(", ", mappings.Select(m => m.State).Distinct())));
        }

        return states;
    }

    public async Task SetEnabledAsync(PipelineQueue queue, bool enabled, CancellationToken cancellationToken)
    {
        var mappings = await ListAsync(queue, cancellationToken);
        if (mappings.Count == 0)
        {
            throw new InvalidOperationException($"Function {FunctionOf(queue)} has no event source mapping to {(enabled ? "resume" : "pause")}.");
        }

        // Only a mapping in the other state is touched. An update that changes nothing is not
        // harmless everywhere: LocalStack 4.4 answered one by disabling the mapping.
        foreach (var mapping in mappings.Where(mapping => IsEnabled(mapping) != enabled))
        {
            await lambda.UpdateEventSourceMappingAsync(
                new UpdateEventSourceMappingRequest { UUID = mapping.UUID, Enabled = enabled }, cancellationToken);
        }
    }

    private static bool IsEnabled(EventSourceMappingConfiguration mapping) =>
        mapping.State is "Enabled" or "Enabling" or "Creating" or "Updating";

    private string FunctionOf(PipelineQueue queue) =>
        queue == PipelineQueue.Ingest ? options.ExtractFunctionName : options.MatchFunctionName;

    private async Task<List<EventSourceMappingConfiguration>> ListAsync(PipelineQueue queue, CancellationToken cancellationToken)
    {
        var response = await lambda.ListEventSourceMappingsAsync(
            new ListEventSourceMappingsRequest { FunctionName = FunctionOf(queue) }, cancellationToken);
        return response.EventSourceMappings ?? [];
    }
}
