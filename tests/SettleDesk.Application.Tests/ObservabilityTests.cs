using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Tests;

public sealed class ObservabilityTests
{
    [Fact]
    public void Stage_durations_are_a_histogram_in_seconds_with_buckets_that_fit_a_stage()
    {
        Instrument? published = null;
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, _) =>
            {
                if (instrument.Meter.Name == MeterMetrics.MeterName && instrument.Name == PipelineMetricNames.StageDuration)
                {
                    published = instrument;
                }
            },
        };
        listener.Start();

        new MeterMetrics().StageFinished(ProcessingStage.Extract, PipelineMetrics.OutcomeSucceeded, TimeSpan.FromMilliseconds(120));

        var histogram = published.Should().BeOfType<Histogram<double>>().Subject;
        histogram.Unit.Should().Be("s");
        histogram.Advice!.HistogramBucketBoundaries.Should().StartWith(0.01).And.EndWith(60);
        histogram.Description.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Flush_runs_the_action_of_the_host_and_does_nothing_without_one()
    {
        var flushed = 0;

        new MeterMetrics(() => flushed++).Flush();
        new MeterMetrics().Flush();

        flushed.Should().Be(1);
    }

    [Fact]
    public void The_document_scope_puts_both_ids_on_the_log_lines_inside_it()
    {
        var logger = new ScopeCapturingLogger();
        var documentId = Guid.NewGuid();
        var submissionId = Guid.NewGuid();

        using (logger.ForDocument(documentId, submissionId))
        {
            logger.Scopes.Should().ContainSingle().Which.Should().BeEquivalentTo(new Dictionary<string, object>
            {
                ["DocumentId"] = documentId,
                ["SubmissionId"] = submissionId,
            });
        }

        logger.Scopes.Should().BeEmpty("the scope ends with the using block");
    }

    private sealed class ScopeCapturingLogger : ILogger
    {
        public List<object> Scopes { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            Scopes.Add(state);
            return new Removal(() => Scopes.Remove(state));
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class Removal(Action remove) : IDisposable
        {
            public void Dispose() => remove();
        }
    }
}
