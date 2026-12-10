using Microsoft.Extensions.Configuration;

namespace SettleDesk.Infrastructure.Extraction;

/// <summary>Settings of the Claude extractor. The key comes from ANTHROPIC_API_KEY and is never logged.</summary>
public sealed record ClaudeExtractionOptions
{
    public const string DefaultModel = "claude-haiku-5-5";

    public string? ApiKey { get; init; }

    /// <summary>Model id, from ANTHROPIC_MODEL. Haiku by default: the task is short structured extraction.</summary>
    public string Model { get; init; } = DefaultModel;

    /// <summary>How many answers are asked for before the document is given up as unreadable.</summary>
    public int MaxAttempts { get; init; } = 3;

    public int MaxTokens { get; init; } = 4096;

    /// <summary>Documents longer than this are rejected instead of being cut, so no field is silently lost.</summary>
    public int MaxDocumentCharacters { get; init; } = 200_000;

    public static ClaudeExtractionOptions FromConfiguration(IConfiguration configuration)
    {
        var defaults = new ClaudeExtractionOptions();
        return new ClaudeExtractionOptions
        {
            ApiKey = NullIfBlank(configuration["Extraction:Claude:ApiKey"]) ?? NullIfBlank(configuration["ANTHROPIC_API_KEY"]),
            Model = NullIfBlank(configuration["Extraction:Claude:Model"]) ?? NullIfBlank(configuration["ANTHROPIC_MODEL"]) ?? defaults.Model,
        };
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
