using SettleDesk.Application.Documents;
using SettleDesk.Contracts.Documents;

namespace SettleDesk.Application.Extraction;

/// <summary>
/// Structured field extraction: turns one document file into an <see cref="ExtractedDocument"/>.
/// Implementations are selected by Extraction:Provider.
/// </summary>
public interface IDocumentExtractor
{
    Task<ExtractedDocument> ExtractAsync(DocumentContent document, CancellationToken cancellationToken);
}

/// <summary>Reads the text of a PDF, one line of the page per line of text.</summary>
public interface IPdfTextReader
{
    /// <exception cref="DocumentUnreadableException">The bytes are not a PDF that can be read.</exception>
    string ReadText(ReadOnlyMemory<byte> pdf);
}

/// <summary>The file could not be read or its fields failed validation. The message is safe to show to an operator.</summary>
public sealed class DocumentUnreadableException : Exception
{
    public DocumentUnreadableException(string message)
        : base(message)
    {
    }

    public DocumentUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
