using SettleDesk.Contracts.Messages;

namespace SettleDesk.Application.Processing;

/// <summary>Hands an extracted document to the matching stage (match-queue).</summary>
public interface IExtractionPublisher
{
    Task PublishAsync(DocumentExtractedMessage message, CancellationToken cancellationToken);
}
