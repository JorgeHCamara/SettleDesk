using SettleDesk.Domain.Common;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Domain.Tests;

public class ProcessingTests
{
    [Theory]
    [InlineData(LedgerStatus.Received, "RECEIVED")]
    [InlineData(LedgerStatus.Extracting, "EXTRACTING")]
    [InlineData(LedgerStatus.Extracted, "EXTRACTED")]
    [InlineData(LedgerStatus.Matching, "MATCHING")]
    [InlineData(LedgerStatus.Completed, "COMPLETED")]
    [InlineData(LedgerStatus.NeedsAttention, "NEEDS_ATTENTION")]
    [InlineData(LedgerStatus.Quarantined, "QUARANTINED")]
    public void A_ledger_status_round_trips_through_its_wire_form(LedgerStatus status, string wire)
    {
        status.ToWire().Should().Be(wire);
        LedgerStatusExtensions.ParseLedgerStatus(wire).Should().Be(status);
    }

    [Fact]
    public void Every_ledger_status_has_a_wire_form()
    {
        foreach (var status in Enum.GetValues<LedgerStatus>())
        {
            LedgerStatusExtensions.ParseLedgerStatus(status.ToWire()).Should().Be(status);
        }
    }

    [Fact]
    public void Unknown_statuses_are_rejected()
    {
        ((Action)(() => LedgerStatusExtensions.ParseLedgerStatus("needs_attention"))).Should().Throw<DomainException>();
        ((Action)(() => ((LedgerStatus)99).ToWire())).Should().Throw<DomainException>();
    }

    [Fact]
    public void An_idempotency_key_is_a_stable_sha256_hex_string()
    {
        var key = IdempotencyKey.Compute("settledesk-documents", "incoming/a/b.pdf", "9b2cf535f27731c974343645a3985328", ProcessingStage.Extract);

        key.Should().MatchRegex("^[0-9a-f]{64}$");
        key.Should().Be(IdempotencyKey.Compute("settledesk-documents", "incoming/a/b.pdf", "9b2cf535f27731c974343645a3985328", ProcessingStage.Extract));
    }

    [Fact]
    public void Quotes_around_an_etag_do_not_change_the_key()
    {
        IdempotencyKey.Compute("b", "k", "\"abc\"", ProcessingStage.Extract)
            .Should().Be(IdempotencyKey.Compute("b", "k", "abc", ProcessingStage.Extract));
    }

    [Fact]
    public void Any_different_input_gives_a_different_key()
    {
        var keys = new[]
        {
            IdempotencyKey.Compute("b", "k", "v1", ProcessingStage.Extract),
            IdempotencyKey.Compute("b2", "k", "v1", ProcessingStage.Extract),
            IdempotencyKey.Compute("b", "k2", "v1", ProcessingStage.Extract),
            IdempotencyKey.Compute("b", "k", "v2", ProcessingStage.Extract),
            IdempotencyKey.Compute("b", "k", "v1", ProcessingStage.Match),
            IdempotencyKey.Compute("b", "k\nv1", "x", ProcessingStage.Extract),
        };

        keys.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData("", "k", "v")]
    [InlineData("b", " ", "v")]
    [InlineData("b", "k", "")]
    public void Missing_inputs_are_rejected(string bucket, string key, string version)
    {
        ((Action)(() => IdempotencyKey.Compute(bucket, key, version, ProcessingStage.Extract))).Should().Throw<DomainException>();
    }
}
