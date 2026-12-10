using SettleDesk.Application.Processing;

namespace SettleDesk.Application.Tests;

public sealed class InvocationBudgetTests
{
    [Theory]
    [InlineData(30, true)]
    [InlineData(10, true)]
    [InlineData(3, true)]
    [InlineData(2.9, false)]
    [InlineData(1.5, false)]
    [InlineData(0, false)]
    public void A_message_is_started_only_with_time_for_the_work_and_for_recording_a_failure(double remainingSeconds, bool expected)
    {
        InvocationBudget.CanStart(TimeSpan.FromSeconds(remainingSeconds)).Should().Be(expected);
    }

    [Fact]
    public void The_work_stops_two_seconds_before_the_invocation_ends()
    {
        InvocationBudget.WorkTime(TimeSpan.FromSeconds(10)).Should().Be(TimeSpan.FromSeconds(8));
        InvocationBudget.WorkTime(TimeSpan.FromSeconds(3)).Should().Be(InvocationBudget.MinimumWork);
    }
}
