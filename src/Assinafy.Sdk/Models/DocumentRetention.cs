using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>Retention period for finished documents in a workspace.</summary>
public sealed record DocumentRetentionSetting
{
    /// <summary>P3M, P6M, P12M, P24M or P60M. Null disables new retention actions.</summary>
    [JsonPropertyName("period")]
    public required string? Period { get; init; }
}

/// <summary>Retention status of one document.</summary>
public sealed record DocumentRetention
{
    /// <summary>Announced hiding date, or null when no hiding is scheduled.</summary>
    [JsonPropertyName("deletes_on")]
    public required DateOnly? DeletesOn { get; init; }

    /// <summary>Whether an owner has permanently excluded this document from retention.</summary>
    [JsonPropertyName("kept")]
    public required bool Kept { get; init; }
}

/// <summary>A document hidden by retention that an owner can still restore.</summary>
public sealed record HiddenDocument
{
    /// <summary>Document identifier.</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>Stored document name, if any.</summary>
    [JsonPropertyName("name")]
    public required string? Name { get; init; }

    /// <summary>Date when retention hid the document.</summary>
    [JsonPropertyName("hidden_on")]
    public required DateOnly HiddenOn { get; init; }

    /// <summary>Scheduled erasure date. Erasure pauses while the plan is ineligible.</summary>
    [JsonPropertyName("erases_on")]
    public required DateOnly ErasesOn { get; init; }
}
