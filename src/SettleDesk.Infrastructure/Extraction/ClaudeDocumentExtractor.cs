using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using FluentValidation;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Contracts.Documents;

namespace SettleDesk.Infrastructure.Extraction;

/// <summary>
/// Structured field extraction with Claude. The PDF text is read the same way as for the
/// deterministic extractor, sent with a JSON schema (structured outputs), and the answer has to
/// pass the same <see cref="ExtractedDocument"/> validation. An answer that fails validation is
/// sent back once per remaining attempt with the errors. Transport errors (429, 5xx,
/// timeouts) are retried by the SDK.
/// </summary>
internal sealed partial class ClaudeDocumentExtractor(
    AnthropicClient client,
    ClaudeExtractionOptions options,
    IPdfTextReader pdfTextReader,
    IValidator<ExtractedDocument> validator,
    ILogger<ClaudeDocumentExtractor> logger) : IDocumentExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string SystemPrompt = PromptFiles.Read("extract-system.md");
    private static readonly string UserPrompt = PromptFiles.Read("extract-user.md");
    private static readonly string RetryPrompt = PromptFiles.Read("extract-retry.md");

    public async Task<ExtractedDocument> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        var text = pdfTextReader.ReadText(document.Bytes);
        if (text.Length > options.MaxDocumentCharacters)
        {
            throw new DocumentUnreadableException(
                $"The document has {text.Length} characters of text; the limit for extraction is {options.MaxDocumentCharacters}.");
        }

        var messages = new List<MessageParam>
        {
            new UserMessageParam { Content = UserPrompt.Replace("{{document_text}}", text, StringComparison.Ordinal) },
        };

        var errors = "no answer";
        for (var attempt = 1; attempt <= options.MaxAttempts; attempt++)
        {
            var answer = await AskAsync(messages, cancellationToken);
            if (TryRead(answer, out var extracted, out errors))
            {
                LogExtracted(logger, options.Model, attempt);
                return extracted!;
            }

            LogInvalidAnswer(logger, attempt, options.MaxAttempts, errors);
            messages.Add(new AssistantMessageParam { Content = answer });
            messages.Add(new UserMessageParam { Content = RetryPrompt.Replace("{{errors}}", errors, StringComparison.Ordinal) });
        }

        throw new DocumentUnreadableException(
            $"Extracted fields are not valid after {options.MaxAttempts} attempts: {errors}");
    }

    private async Task<string> AskAsync(List<MessageParam> messages, CancellationToken cancellationToken)
    {
        Message response;
        try
        {
            response = await client.Messages.Create(
                new MessageCreateParams
                {
                    Model = options.Model,
                    MaxTokens = options.MaxTokens,
                    System = SystemPrompt,
                    Messages = messages,
                    OutputConfig = new OutputConfig
                    {
                        // Reading labelled fields needs little deliberation.
                        Effort = Effort.Low,
                        Format = new JsonOutputFormat { Schema = ExtractionSchema.Value },
                    },
                },
                cancellationToken);
        }
        catch (AnthropicUnauthorizedException exception)
        {
            throw new InvalidOperationException("The Claude API rejected the key in ANTHROPIC_API_KEY.", exception);
        }
        catch (AnthropicNotFoundException exception)
        {
            throw new InvalidOperationException($"The Claude API does not know the model '{options.Model}'. Check ANTHROPIC_MODEL.", exception);
        }

        var stopReason = response.StopReason?.Raw();
        if (stopReason == "refusal")
        {
            throw new DocumentUnreadableException("Claude declined to read this document.");
        }

        if (stopReason == "max_tokens")
        {
            throw new DocumentUnreadableException("Claude's answer was cut off before the fields were complete.");
        }

        var answer = string.Concat(response.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text));
        return answer.Length > 0 ? answer : throw new DocumentUnreadableException("Claude returned no fields for this document.");
    }

    private bool TryRead(string answer, out ExtractedDocument? extracted, out string errors)
    {
        try
        {
            extracted = JsonSerializer.Deserialize<ExtractedDocument>(answer, JsonOptions);
        }
        catch (JsonException exception)
        {
            extracted = null;
            errors = $"The answer is not the expected JSON: {exception.Message}";
            return false;
        }

        if (extracted is null)
        {
            errors = "The answer is empty.";
            return false;
        }

        extracted = Normalize(extracted);
        var validation = validator.Validate(extracted);
        errors = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        return validation.IsValid;
    }

    /// <summary>Tidies what a model may vary: surrounding spaces, empty strings, letter case of codes.</summary>
    private static ExtractedDocument Normalize(ExtractedDocument document) => document with
    {
        DocumentType = document.DocumentType?.Trim() ?? string.Empty,
        DocumentReference = document.DocumentReference?.Trim() ?? string.Empty,
        ContractReference = Clean(document.ContractReference),
        Commodity = Clean(document.Commodity),
        QuantityUnit = Clean(document.QuantityUnit)?.ToLowerInvariant(),
        Currency = Clean(document.Currency)?.ToUpperInvariant(),
        PortOfLoading = Clean(document.PortOfLoading),
        PortOfDischarge = Clean(document.PortOfDischarge),
        Parties = new ExtractedParties
        {
            Seller = Clean(document.Parties?.Seller),
            Buyer = Clean(document.Parties?.Buyer),
            Broker = Clean(document.Parties?.Broker),
            Carrier = Clean(document.Parties?.Carrier),
        },
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [LoggerMessage(Level = LogLevel.Information, Message = "Claude extraction with {Model} passed validation on attempt {Attempt}")]
    private static partial void LogExtracted(ILogger logger, string model, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Claude extraction attempt {Attempt} of {MaxAttempts} failed validation: {Errors}")]
    private static partial void LogInvalidAnswer(ILogger logger, int attempt, int maxAttempts, string errors);
}

/// <summary>The JSON schema sent with every request. Every property is required; absent fields are null.</summary>
internal static class ExtractionSchema
{
    private const string Json = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["documentType", "documentReference", "contractReference", "parties", "commodity", "quantity",
                       "quantityUnit", "grossWeightKg", "netWeightKg", "currency", "unitPrice", "totalAmount",
                       "documentDate", "portOfLoading", "portOfDischarge"],
          "properties": {
            "documentType": { "type": "string", "enum": ["BillOfLading", "CommercialInvoice", "PackingList"] },
            "documentReference": { "type": "string", "description": "The document's own number, for example INV-8841." },
            "contractReference": { "type": ["string", "null"], "description": "The purchase contract number, for example CTR-1042." },
            "parties": {
              "type": "object",
              "additionalProperties": false,
              "required": ["seller", "buyer", "broker", "carrier"],
              "properties": {
                "seller": { "type": ["string", "null"] },
                "buyer": { "type": ["string", "null"] },
                "broker": { "type": ["string", "null"] },
                "carrier": { "type": ["string", "null"] }
              }
            },
            "commodity": { "type": ["string", "null"] },
            "quantity": { "type": ["number", "null"], "description": "Count of packages or units." },
            "quantityUnit": { "type": ["string", "null"], "description": "Singular, lower case, for example tonne." },
            "grossWeightKg": { "type": ["number", "null"] },
            "netWeightKg": { "type": ["number", "null"] },
            "currency": { "type": ["string", "null"], "description": "ISO 4217 code, upper case." },
            "unitPrice": { "type": ["number", "null"] },
            "totalAmount": { "type": ["number", "null"] },
            "documentDate": { "type": ["string", "null"], "description": "YYYY-MM-DD" },
            "portOfLoading": { "type": ["string", "null"] },
            "portOfDischarge": { "type": ["string", "null"] }
          }
        }
        """;

    public static readonly IReadOnlyDictionary<string, JsonElement> Value =
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Json)!;
}

/// <summary>The prompt files next to this class, embedded in the assembly so a Lambda package carries them.</summary>
internal static class PromptFiles
{
    public static string Read(string fileName)
    {
        var resource = $"SettleDesk.Infrastructure.Extraction.Prompts.{fileName}";
        using var stream = typeof(PromptFiles).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Prompt file {fileName} is not embedded in the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }
}
