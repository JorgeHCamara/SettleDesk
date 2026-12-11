using Amazon.StepFunctions;
using Amazon.StepFunctions.Model;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Reconciliation;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// Starts the reconciliation state machine by hand. The execution is named after the run id,
/// and Step Functions allows one execution per name, so the same run id never starts twice.
/// </summary>
internal sealed class StepFunctionsReconciliationTrigger(IAmazonStepFunctions stepFunctions, AwsOptions options)
    : IReconciliationTrigger
{
    public async Task<ReconciliationRunResultDto> StartAsync(Guid runId, CancellationToken cancellationToken)
    {
        var stateMachineArn = options.ReconciliationStateMachineArn
            ?? throw new ReconciliationNotConfiguredException();
        var name = $"manual-{runId:D}";
        var executionArn = $"{stateMachineArn.Replace(":stateMachine:", ":execution:", StringComparison.Ordinal)}:{name}";

        try
        {
            await stepFunctions.DescribeExecutionAsync(
                new DescribeExecutionRequest { ExecutionArn = executionArn }, cancellationToken);
            return new ReconciliationRunResultDto(name, executionArn, AlreadyRun: true);
        }
        catch (ExecutionDoesNotExistException)
        {
            // The usual case: this run id is new.
        }

        try
        {
            var started = await stepFunctions.StartExecutionAsync(
                new StartExecutionRequest { StateMachineArn = stateMachineArn, Name = name, Input = "{}" },
                cancellationToken);
            return new ReconciliationRunResultDto(name, started.ExecutionArn, AlreadyRun: false);
        }
        catch (ExecutionAlreadyExistsException)
        {
            // Two requests with one run id at the same moment: the other one started it.
            return new ReconciliationRunResultDto(name, executionArn, AlreadyRun: true);
        }
    }
}
