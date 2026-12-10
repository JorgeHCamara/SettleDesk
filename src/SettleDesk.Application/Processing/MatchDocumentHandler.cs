using System.Text.Json;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Settlement;
using SettleDesk.Contracts.Documents;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Application.Processing;

/// <summary>One delivery of a message from match-queue.</summary>
public sealed record MatchDocumentCommand(DocumentExtractedMessage Message, int ReceiveCount);

/// <summary>
/// The match stage. A commercial invoice becomes an <see cref="Invoice"/> compared with its
/// contract and delivery: Matched ends the ledger at COMPLETED, a discrepancy holds the invoice
/// and sets NEEDS_ATTENTION. Bills of lading and packing lists carry no money and complete
/// as they are. Two guards stop a second invoice: the idempotency claim taken before any work,
/// and the unique index on reference and issuer.
/// </summary>
public sealed partial class MatchDocumentHandler(
    ILedger ledger,
    IIdempotencyStore idempotency,
    ISettlementRepository settlement,
    IMetrics metrics,
    MatchingPolicy policy,
    PipelineOptions options,
    TimeProvider timeProvider,
    ILogger<MatchDocumentHandler> logger)
{
    public async Task HandleAsync(MatchDocumentCommand command, CancellationToken cancellationToken)
    {
        var message = command.Message;
        using var scope = logger.ForDocument(message.DocumentId, message.SubmissionId);
        var started = timeProvider.GetTimestamp();
        var key = IdempotencyKey.Compute(message.Bucket, message.ObjectKey, message.ETag, ProcessingStage.Match);

        switch (await idempotency.TryBeginAsync(key, ProcessingStage.Match, message.DocumentId, cancellationToken))
        {
            case IdempotencyClaim.AlreadyCompleted:
                metrics.IdempotencyRejected(ProcessingStage.Match);
                metrics.StageFinished(ProcessingStage.Match, PipelineMetrics.OutcomeDuplicate, timeProvider.GetElapsedTime(started));
                LogDuplicate(logger, message.DocumentId, command.ReceiveCount);
                return;
            case IdempotencyClaim.InProgress:
                throw new WorkInProgressException(key);
        }

        try
        {
            await ledger.RecordAttemptAsync(
                new LedgerUpdate { DocumentId = message.DocumentId, SubmissionId = message.SubmissionId, NewStatus = LedgerStatus.Matching },
                cancellationToken);

            var item = await ledger.GetAsync(message.DocumentId, cancellationToken);
            if (item?.ExtractionResultJson is not { } json
                || JsonSerializer.Deserialize<ExtractedDocument>(json, ExtractDocumentHandler.ResultJsonOptions) is not { } extracted)
            {
                throw new InvalidOperationException($"Document {message.DocumentId} has no extraction result in the ledger.");
            }

            var status = string.Equals(extracted.DocumentType, nameof(DocumentType.CommercialInvoice), StringComparison.Ordinal)
                ? await SettleInvoiceAsync(message, extracted, cancellationToken)
                : LedgerStatus.Completed;

            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = message.DocumentId,
                    SubmissionId = message.SubmissionId,
                    NewStatus = status,
                    IdempotencyKey = key,
                    Attempt = new LedgerAttempt(timeProvider.GetUtcNow(), ProcessingStage.Match, AttemptOutcome.Succeeded, command.ReceiveCount),
                },
                cancellationToken);

            await idempotency.CompleteAsync(key, cancellationToken);
            metrics.StageFinished(ProcessingStage.Match, PipelineMetrics.OutcomeSucceeded, timeProvider.GetElapsedTime(started));
            LogMatched(logger, message.DocumentId, extracted.DocumentType, status.ToWire(), command.ReceiveCount);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            metrics.StageFinished(ProcessingStage.Match, PipelineMetrics.OutcomeFailed, timeProvider.GetElapsedTime(started));
            await idempotency.ReleaseAsync(key, cancellationToken);
            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = message.DocumentId,
                    SubmissionId = message.SubmissionId,
                    NewStatus = command.ReceiveCount >= options.MaxReceiveCount ? LedgerStatus.NeedsAttention : null,
                    Attempt = new LedgerAttempt(
                        timeProvider.GetUtcNow(), ProcessingStage.Match, AttemptOutcome.Failed, command.ReceiveCount, Describe(exception)),
                },
                cancellationToken);

            LogFailed(logger, exception, message.DocumentId, command.ReceiveCount, options.MaxReceiveCount);
            throw;
        }
    }

    private async Task<LedgerStatus> SettleInvoiceAsync(
        DocumentExtractedMessage message, ExtractedDocument extracted, CancellationToken cancellationToken)
    {
        var facts = new InvoiceFacts(
            extracted.DocumentReference,
            extracted.ContractReference,
            extracted.Parties.Seller,
            extracted.Commodity,
            extracted.Quantity ?? 0m,
            extracted.TotalAmount,
            extracted.Currency,
            extracted.DocumentDate);

        var candidates = await settlement.ListContractCandidatesAsync(cancellationToken);
        var resolved = ContractResolver.Resolve(facts, candidates, policy);
        var delivery = resolved is null
            ? null
            : DeliverySelector.Select(facts.Quantity, await settlement.ListDeliveriesAsync(resolved.Contract.Id, cancellationToken));

        var now = timeProvider.GetUtcNow();
        var invoice = new Invoice(
            Guid.CreateVersion7(),
            facts.Reference,
            extracted.Parties.Seller ?? resolved?.SellerName ?? string.Empty,
            resolved?.Contract.SellerId,
            resolved?.Contract.Id,
            delivery?.Id,
            message.DocumentId,
            message.SubmissionId,
            facts.Amount ?? 0m,
            facts.Currency,
            facts.Quantity,
            extracted.QuantityUnit ?? resolved?.Contract.Unit,
            now);

        var added = invoice.ApplyFindings(InvoiceMatcher.Evaluate(facts, resolved?.Contract, delivery, policy), now);
        var audit = invoice.Status == InvoiceStatus.Matched
            ? AuditEntry.For(now, AuditEntry.MatchWorker, AuditActions.InvoiceMatched, AuditActions.InvoiceEntity, invoice.Id,
                $"{invoice.Reference} matched contract {resolved!.Contract.Reference}.")
            : AuditEntry.For(now, AuditEntry.MatchWorker, AuditActions.InvoiceHeld, AuditActions.InvoiceEntity, invoice.Id,
                $"{invoice.Reference} held: {string.Join("; ", added.Select(d => d.Detail))}");

        if (!await settlement.TryAddInvoiceAsync(invoice, [audit], cancellationToken))
        {
            // The same invoice arrived another way (a second upload of the same document, or a
            // claim that expired). The first one stands and this document is done.
            metrics.IdempotencyRejected(ProcessingStage.Match);
            LogInvoiceExists(logger, invoice.Reference, message.DocumentId);
            return LedgerStatus.Completed;
        }

        return invoice.Status == InvoiceStatus.Matched ? LedgerStatus.Completed : LedgerStatus.NeedsAttention;
    }

    private static string Describe(Exception exception)
    {
        var text = $"{exception.GetType().Name}: {exception.Message}";
        return text.Length <= ExtractDocumentHandler.ErrorMaxLength ? text : text[..ExtractDocumentHandler.ErrorMaxLength];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Duplicate delivery {ReceiveCount} for document {DocumentId} dropped: matching already done")]
    private static partial void LogDuplicate(ILogger logger, Guid documentId, int receiveCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invoice {InvoiceReference} already exists; document {DocumentId} adds no second invoice")]
    private static partial void LogInvoiceExists(ILogger logger, string invoiceReference, Guid documentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Matched document {DocumentId} ({DocumentType}) to {Status} on delivery {ReceiveCount}")]
    private static partial void LogMatched(ILogger logger, Guid documentId, string documentType, string status, int receiveCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Matching of document {DocumentId} failed on delivery {ReceiveCount} of {MaxReceiveCount}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid documentId, int receiveCount, int maxReceiveCount);
}
