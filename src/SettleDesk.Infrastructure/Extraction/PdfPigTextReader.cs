using System.Text;
using SettleDesk.Application.Extraction;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SettleDesk.Infrastructure.Extraction;

/// <summary>Reads PDF text with PdfPig, in reading order, one line of the page per line.</summary>
internal sealed class PdfPigTextReader : IPdfTextReader
{
    public string ReadText(ReadOnlyMemory<byte> pdf)
    {
        string text;
        try
        {
            using var document = PdfDocument.Open(pdf.ToArray());
            var builder = new StringBuilder();
            foreach (var page in document.GetPages())
            {
                builder.Append(ContentOrderTextExtractor.GetText(page)).Append('\n');
            }

            text = builder.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // PdfPig throws many exception types for damaged files. They all mean the same here.
            throw new DocumentUnreadableException("The file is not a readable PDF.", exception);
        }

        return string.IsNullOrWhiteSpace(text)
            ? throw new DocumentUnreadableException("The PDF has no text to read.")
            : text;
    }
}
