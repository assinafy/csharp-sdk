using System.Text.Json;
using System.Text.Json.Serialization;
using Assinafy.Sdk.Exceptions;

namespace Assinafy.Sdk.Models;

/// <summary>Role and transfer eligibility for the verified participant.</summary>
public sealed record SignerWorkflow
{
    /// <summary>Participant role, signer or approver.</summary>
    [JsonPropertyName("role")]
    public required string Role { get; init; }

    /// <summary>Server-provided transfer scope, or null when handoff is unavailable.</summary>
    [JsonPropertyName("handoff")]
    public JsonElement? Handoff { get; init; }

    /// <summary>Read <see cref="Handoff"/> as the documents and channels to use with <c>Signing.HandoffAsync</c>.</summary>
    /// <returns>The typed preview, or <see langword="null"/> when handoff is unavailable.</returns>
    /// <exception cref="SerializationException">The handoff data does not match the documented shape.</exception>
    public SignerReplacementPreview? GetHandoffPreview()
    {
        if (Handoff is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } handoff) return null;
        try { return handoff.Deserialize<SignerReplacementPreview>(); }
        catch (JsonException ex) { throw new SerializationException("The handoff preview could not be read.", ex); }
    }
}

/// <summary>Transfer pending documents to a new recipient using the original invitation channels.</summary>
public sealed class SignerHandoffRequest
{
    /// <summary>Pending document IDs in the order supplied by the workflow.</summary>
    public required IReadOnlyList<string> DocumentIds { get; set; }

    /// <summary>New recipient's full name.</summary>
    public required string FullName { get; set; }

    /// <summary>Reason for the transfer, up to 255 characters.</summary>
    public required string Reason { get; set; }

    /// <summary>Recipient email for email invitations.</summary>
    public string? Email { get; set; }

    /// <summary>Recipient phone number for WhatsApp invitations.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }
}

/// <summary>Result of starting an ICP-Brasil digital-certificate signing session.</summary>
public sealed record CertificateStartResult
{
    /// <summary>Web PKI signing token to sign and pass to the completion endpoint.</summary>
    [JsonPropertyName("token")]
    public string Token { get; init; } = string.Empty;

    /// <summary>Returns a redacted representation that does not expose the signing token.</summary>
    public override string ToString() => $"{nameof(CertificateStartResult)} {{ <redacted> }}";
}

/// <summary>Result of completing an ICP-Brasil digital-certificate signature.</summary>
public sealed record CertificateCompleteResult
{
    /// <summary>Name read from the certificate used to sign.</summary>
    [JsonPropertyName("signerName")]
    public string SignerName { get; init; } = string.Empty;
}

/// <summary>
/// One field value submitted by a signer when signing an assignment.
/// Per the Assinafy docs the Sign endpoint expects camelCase keys
/// (<c>itemId</c>, <c>fieldId</c>, <c>pageId</c>, <c>value</c>),
/// unlike the rest of the API which uses snake_case.
/// </summary>
public sealed class SignAssignmentValue
{
    /// <summary>The assignment item ID.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; set; }

    /// <summary>ID of the field associated with the item.</summary>
    [JsonPropertyName("fieldId")]
    public required string FieldId { get; set; }

    /// <summary>The page ID.</summary>
    [JsonPropertyName("pageId")]
    public required string PageId { get; set; }

    /// <summary>Text or exact choice label. Leave all three values unset for an empty optional item.</summary>
    [JsonIgnore]
    public string? Value { get; set; }

    /// <summary>JSON boolean for a checkbox. Required checkboxes must be true.</summary>
    [JsonIgnore]
    public bool? CheckboxValue { get; set; }

    /// <summary>JSON number for a numeric item.</summary>
    [JsonIgnore]
    public decimal? NumberValue { get; set; }

    [JsonInclude, JsonPropertyName("value")]
    internal object? SubmittedValue
    {
        get => (Value, CheckboxValue, NumberValue) switch
        {
            (_, null, null) => Value,
            (null, bool ticked, null) => ticked,
            (null, null, decimal number) => number,
            _ => throw new ValidationException("Specify only one value per assignment item."),
        };
        init
        {
            if (value is not JsonElement json) return;
            switch (json.ValueKind)
            {
                case JsonValueKind.String: Value = json.GetString(); break;
                case JsonValueKind.True or JsonValueKind.False: CheckboxValue = json.GetBoolean(); break;
                case JsonValueKind.Number when json.TryGetDecimal(out var number): NumberValue = number; break;
                default: throw new JsonException("Expected text, a boolean or a decimal assignment value.");
            }
        }
    }
}

/// <summary>
/// Body for <c>PUT /signers/documents/sign-multiple</c>. Signs several documents in one
/// request; each must be prepared for the <c>virtual</c> method. Uses the signer access code.
/// </summary>
public sealed class SignMultipleDocumentsRequest
{
    /// <summary>IDs of the documents to sign.</summary>
    public required IReadOnlyList<string> DocumentIds { get; set; }
}

/// <summary>
/// Body for <c>PUT /signers/documents/decline-multiple</c>. Declines several documents
/// in one request. Uses the signer access code.
/// </summary>
public sealed class DeclineMultipleDocumentsRequest
{
    /// <summary>IDs of the documents to decline.</summary>
    public required IReadOnlyList<string> DocumentIds { get; set; }

    /// <summary>Reason for declining.</summary>
    public required string DeclineReason { get; set; }
}

/// <summary>
/// Body for <c>PUT /documents/{document_id}/assignments/{assignment_id}/reject</c>
/// (the signer declines to sign). Uses the signer access code.
/// </summary>
public sealed class DeclineAssignmentRequest
{
    /// <summary>Descriptive reason for declining.</summary>
    public required string DeclineReason { get; set; }
}

/// <summary>
/// Filters shared by the signer-document list and search methods.
/// </summary>
public sealed class SignerDocumentListParams
{
    /// <summary>Only documents of this envelope.</summary>
    public string? EnvelopeId { get; set; }

    /// <summary>Only documents in this status.</summary>
    public string? Status { get; set; }

    /// <summary>Only documents sent with this assignment method, <c>virtual</c> or <c>collect</c>.</summary>
    public string? Method { get; set; }

    /// <summary>Only documents matching this text.</summary>
    public string? Search { get; set; }

    /// <summary>Comma-separated tag IDs. Accepted only by the <c>AsWorkspaceAsync</c> methods.</summary>
    public string? Tags { get; set; }

    /// <summary>Sort attribute; prefix with <c>-</c> for descending.</summary>
    public string? Sort { get; set; }

    /// <summary>1-based page number.</summary>
    public int? Page { get; set; }

    /// <summary>Items per page: 20 by default, at most 50.</summary>
    public int? PerPage { get; set; }
}

/// <summary>Well-known signature image types accepted by the signature upload/download endpoints (the <c>type</c> query parameter).</summary>
public static class SignatureImageTypes
{
    /// <summary>The signer's full signature image.</summary>
    public const string Signature = "signature";

    /// <summary>The signer's initials image.</summary>
    public const string Initial = "initial";
}

/// <summary>Optional scroll requirement, envelope navigation and terms flag for the signer-facing document read.</summary>
public sealed class SigningDocumentParams
{
    /// <summary>Request the scroll requirement while the signer code is open.</summary>
    public bool ExpandRequireScrollToEnd { get; set; }

    /// <summary>Record terms acceptance. Certificate signing still requires data confirmation first.</summary>
    public bool? HasAcceptedTerms { get; set; }

    /// <summary>Include the code's envelope ID and name, including after access closes.</summary>
    public bool ExpandEnvelope { get; set; }

    /// <summary>Open another document of the same envelope that this signer is on.</summary>
    public string? DocumentId { get; set; }
}

/// <summary>Certified-copy availability, also returned after requesting a new download link.</summary>
public sealed record CertifiedCopyStatus
{
    /// <summary>Whether the signer can request another certified-copy message.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Email or Whatsapp, or null when no channel is available.</summary>
    [JsonPropertyName("notification_method")]
    public string? NotificationMethod { get; init; }

    /// <summary>Remaining WhatsApp resends, or null for email.</summary>
    [JsonPropertyName("resends_left")]
    public int? ResendsLeft { get; init; }

    /// <summary>Masked destination, present after a successful resend.</summary>
    [JsonPropertyName("sent_to")]
    public string? SentTo { get; init; }
}
