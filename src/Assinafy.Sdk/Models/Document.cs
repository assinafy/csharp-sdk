using System.Text.Json;
using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>
/// One supported document status and whether documents in that status can be
/// deleted. Returned by <c>GET /v1/documents/statuses</c>.
/// </summary>
public sealed record DocumentStatusInfo
{
    /// <summary>
    /// Status code, one of <c>uploading</c>, <c>uploaded</c>, <c>metadata_processing</c>,
    /// <c>metadata_ready</c>, <c>expired</c>, <c>certificating</c>, <c>certificated</c>,
    /// <c>rejected_by_signer</c>, <c>pending_signature</c>, <c>pending_identity_review</c>, <c>rejected_by_user</c>, or <c>failed</c>.
    /// </summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>Whether a document in this status can be deleted.</summary>
    [JsonPropertyName("deletable")]
    public bool Deletable { get; init; }
}

/// <summary>
/// Download URLs for a document's generated artifacts, keyed by artifact name
/// (see <see cref="DocumentArtifactNames"/>). Each URL is <see langword="null"/>
/// until the corresponding artifact has been produced.
/// </summary>
public sealed record DocumentArtifacts
{
    /// <summary>URL of the original uploaded PDF, or <see langword="null"/> if unavailable.</summary>
    [JsonPropertyName("original")]
    public string? Original { get; init; }

    /// <summary>URL of the signed and certificated PDF, or <see langword="null"/> if not yet produced.</summary>
    [JsonPropertyName("certificated")]
    public string? Certificated { get; init; }

    /// <summary>URL of the standalone certificate page, or <see langword="null"/> if not yet produced.</summary>
    [JsonPropertyName("certificate-page")]
    public string? CertificatePage { get; init; }

    /// <summary>URL of the signed PDF using the PAdES signature format, or <see langword="null"/> if unavailable.</summary>
    [JsonPropertyName("pades")]
    public string? Pades { get; init; }

    /// <summary>URL of the ZIP containing the original, certificated PDF, certificate page, and PAdES artifact when available, or <see langword="null"/> if not yet produced.</summary>
    [JsonPropertyName("bundle")]
    public string? Bundle { get; init; }

    /// <summary>URL of the document's first-page thumbnail image, or <see langword="null"/> if unavailable.</summary>
    [JsonPropertyName("thumbnail")]
    public string? Thumbnail { get; init; }
}

/// <summary>Shared page geometry returned for both document and template pages.</summary>
public abstract record PageBase
{
    /// <summary>Unique identifier of the page.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>1-based page number within the document.</summary>
    [JsonPropertyName("number")]
    public int Number { get; init; }

    /// <summary>Page height in pixels.</summary>
    [JsonPropertyName("height")]
    public int Height { get; init; }

    /// <summary>Page width in pixels.</summary>
    [JsonPropertyName("width")]
    public int Width { get; init; }

    /// <summary>URL to download the rendered page image, or <see langword="null"/> when unavailable.</summary>
    [JsonPropertyName("download_url")]
    public string? DownloadUrl { get; init; }
}

/// <summary>A single rendered page of a document.</summary>
public sealed record DocumentPage : PageBase;

/// <summary>A document and its current lifecycle state, as returned in list responses.</summary>
public record DocumentListItem
{
    /// <summary>Whether everyone signed and only certification is pending. Returned by search with expand=awaiting_certification.</summary>
    [JsonPropertyName("awaiting_certification")]
    public bool? AwaitingCertification { get; init; }

    /// <summary>Whether the current code meets this document's verification requirements. Only supplied on signer lists.</summary>
    [JsonPropertyName("is_readable")]
    public bool? IsReadable { get; init; }

    /// <summary>Filing team, or null when unfiled or omitted by the endpoint.</summary>
    [JsonPropertyName("team_id")]
    public string? TeamId { get; init; }

    /// <summary>Resource type name; present in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Unique identifier of the document.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Identifier of the workspace account the document belongs to.</summary>
    [JsonPropertyName("account_id")]
    public string? AccountId { get; init; }

    /// <summary>Identifier of the template the document was created from, or <see langword="null"/> when uploaded directly.</summary>
    [JsonPropertyName("template_id")]
    public string? TemplateId { get; init; }

    /// <summary>Document name (title).</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Status code — see <see cref="DocumentStatusInfo"/> and <c>GET /v1/documents/statuses</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The signature request (signers, method, expiry) created for this document, or <see langword="null"/> before one exists.</summary>
    [JsonPropertyName("assignment")]
    public Assignment? Assignment { get; init; }

    /// <summary>Download URLs for the document's generated artifacts.</summary>
    [JsonPropertyName("artifacts")]
    public DocumentArtifacts? Artifacts { get; init; }

    /// <summary>The rendered pages of the document.</summary>
    [JsonPropertyName("pages")]
    public IReadOnlyList<DocumentPage> Pages { get; init; } = [];

    /// <summary>ISO-8601 date-time the document was created.</summary>
    [JsonPropertyName("created_at")]
    public string CreatedAt { get; init; } = string.Empty;

    /// <summary>ISO-8601 date-time the document was last updated, or <see langword="null"/>.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }

    /// <summary>Whether the document is closed. A signer read made after access closes omits it and reads <see langword="false"/>; use <see cref="Status"/> there.</summary>
    [JsonPropertyName("is_closed")]
    public bool IsClosed { get; init; }

    /// <summary>URL where the document can be signed, or <see langword="null"/> when not applicable.</summary>
    [JsonPropertyName("signing_url")]
    public string? SigningUrl { get; init; }

    /// <summary>Public verification code printed on the certificate page, or <see langword="null"/> before certification or on older documents without a code.</summary>
    [JsonPropertyName("verification_code")]
    public string? VerificationCode { get; init; }

    /// <summary>Public verification page URL, or <see langword="null"/> before certification.</summary>
    [JsonPropertyName("verification_url")]
    public string? VerificationUrl { get; init; }

    /// <summary>Reason a signer gave for declining; only present when the access token belongs to the document's creator.</summary>
    [JsonPropertyName("decline_reason")]
    public string? DeclineReason { get; init; }

    /// <summary>The signer who declined the document, or <see langword="null"/> when it was not declined.</summary>
    [JsonPropertyName("declined_by")]
    public Signer? DeclinedBy { get; init; }

    /// <summary>Workspace tags attached to the document. Always empty when the signer reads it with their access code.</summary>
    [JsonPropertyName("tags")]
    public IReadOnlyList<Tag> Tags { get; init; } = [];

    /// <summary>Returns a redacted representation that does not expose the signing link.</summary>
    public override string ToString() => $"{nameof(DocumentListItem)} {{ <redacted> }}";
}

/// <summary>
/// Full document payload returned by single-document endpoints. Extends
/// <see cref="DocumentListItem"/> with the envelope expansion and, on signer reads, the
/// <c>current_signer</c>, closed-access flag, and certified-copy availability.
/// </summary>
public sealed record DocumentDetails : DocumentListItem
{
    /// <summary>Whether signing requires a scroll declaration. Null when not expanded or the access code is closed.</summary>
    [JsonPropertyName("require_scroll_to_end")]
    public bool? RequireScrollToEnd { get; init; }

    /// <summary>Envelope identifier on workspace reads with expand=envelope_id; null for standalone or removed documents.</summary>
    [JsonPropertyName("envelope_id")]
    public string? EnvelopeId { get; init; }

    /// <summary>Envelope identity when expand=envelope is requested. A signer code may still reach its envelope after its own document is removed.</summary>
    [JsonPropertyName("envelope")]
    public DocumentEnvelopeReference? Envelope { get; init; }

    /// <summary>Whether the signer access code has closed. A closed signing read returns only minimal document and signer details.</summary>
    [JsonPropertyName("is_signer_access_closed")]
    public bool? IsSignerAccessClosed { get; init; }

    /// <summary>Whether the signer may request another certified copy and which channel will deliver it.</summary>
    [JsonPropertyName("certified_copy")]
    public CertifiedCopyStatus? CertifiedCopy { get; init; }

    /// <summary>Whether contract terms are available on this document or its amendment family. Reported only for workspace detail requests when contract tracking is enabled; <see langword="null"/> means unknown.</summary>
    [JsonPropertyName("has_contract")]
    public bool? HasContract { get; init; }

    /// <summary>Not part of the document payload; read the activity log with <c>Documents.ActivitiesAsync</c>.</summary>
    [Obsolete("The document payload carries no activities. Use Documents.ActivitiesAsync.")]
    [JsonPropertyName("activities")]
    public IReadOnlyList<DocumentActivity>? Activities { get; init; }

    /// <summary>On signer reads, the access code's own signer with its <c>verification_method</c>, <c>notification_methods</c>, and <c>completed</c> (whether they have signed); a closed code returns only the ID and those fields. <see langword="null"/> on workspace reads.</summary>
    [JsonPropertyName("current_signer")]
    public AssignmentSigner? CurrentSigner { get; init; }

    /// <summary>Returns a redacted representation that does not expose the signing link.</summary>
    public override string ToString() => $"{nameof(DocumentDetails)} {{ <redacted> }}";
}

/// <summary>A single entry in a document's activity (audit) log.</summary>
public sealed record DocumentActivity
{
    /// <summary>Unique identifier of the activity entry.</summary>
    [JsonPropertyName("id")]
    public long Id { get; init; }

    /// <summary>Event type code.</summary>
    [JsonPropertyName("event")]
    public string Event { get; init; } = string.Empty;

    /// <summary>Human-readable message describing the event, or <see langword="null"/>.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>Event-specific payload snapshot; its keys vary per event.</summary>
    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; init; }

    /// <summary>Request origin when available, carrying <c>ip</c>, <c>user-agent</c> and, when known, an approximate <c>location</c>.</summary>
    [JsonPropertyName("origin")]
    public JsonElement? Origin { get; init; }

    /// <summary>ISO-8601 date-time the activity was recorded.</summary>
    [JsonPropertyName("created_at")]
    public string CreatedAt { get; init; } = string.Empty;
}

/// <summary>Minimal document details exposed by the public (signer-facing) document endpoints.</summary>
public sealed record PublicDocumentInfo
{
    /// <summary>Resource type name; present in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Unique identifier of the document.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Document name (title).</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Number of pages in the document, as a string.</summary>
    [JsonPropertyName("page_count")]
    public string? PageCount { get; init; }

    /// <summary>Display name of the document's creator, or <see langword="null"/>.</summary>
    [JsonPropertyName("created_by")]
    public string? CreatedBy { get; init; }
}

/// <summary>Result of <c>PUT /v1/public/documents/{document_id}/send-token</c>: the signature request was accepted for resending, which does not confirm delivery.</summary>
public sealed record SendDocumentTokenResult
{
    /// <summary>The document whose signature request was resent.</summary>
    [JsonPropertyName("document")]
    public PublicDocumentInfo? Document { get; init; }

    /// <summary>Delivery channel used (<c>email</c>).</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>The signer e-mail address the request was resent to.</summary>
    [JsonPropertyName("recipient")]
    public string Recipient { get; init; } = string.Empty;
}

/// <summary>
/// Certification details returned when verifying a signed document by its signature hash.
/// The call always returns <c>200</c>: when the hash is unknown or the document is not signed,
/// <see cref="IsValid"/> is <see langword="false"/>, the other fields are <see langword="null"/>,
/// and <see cref="Message"/> explains why.
/// </summary>
public sealed record DocumentVerificationResult
{
    /// <summary>ISO 8601 erasure time. Verification by hash survives retention erasure.</summary>
    [JsonPropertyName("erased_at")]
    public string? ErasedAt { get; init; }

    /// <summary>The document signature hash that was looked up.</summary>
    [JsonPropertyName("hash")]
    public string Hash { get; init; } = string.Empty;

    /// <summary>Identifier of the matched document, or <see langword="null"/> when the hash was not found.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>Agreement code printed on the document certificate, or <see langword="null"/> when the API returns none.</summary>
    [JsonPropertyName("agreement_code")]
    public string? AgreementCode { get; init; }

    /// <summary>Status code of the matched document, or <see langword="null"/> when not valid.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; init; }

    /// <summary>Number of pages in the document, as a string.</summary>
    [JsonPropertyName("page_count")]
    public string? PageCount { get; init; }

    /// <summary>Total number of signers, as a string; <see langword="null"/> when the document hides its signer count.</summary>
    [JsonPropertyName("signer_count")]
    public string? SignerCount { get; init; }

    /// <summary>Number of signers who have completed signing; <see langword="null"/> when the document hides its signer count.</summary>
    [JsonPropertyName("completed_count")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public int? CompletedCount { get; init; }

    /// <summary>ISO-8601 date-time the last signature was made, or <see langword="null"/>.</summary>
    [JsonPropertyName("completed_at")]
    public string? CompletedAt { get; init; }

    /// <summary>ISO-8601 certification time, or null when no certificate was generated.</summary>
    [JsonPropertyName("certificated_at")]
    public string? CertificatedAt { get; init; }

    /// <summary>ISO-8601 date-time this verification request ran; not the signing or certification time.</summary>
    [JsonPropertyName("verified_at")]
    public string? VerifiedAt { get; init; }

    /// <summary>Whether the hash resolves to a valid, signed document.</summary>
    [JsonPropertyName("is_valid")]
    public bool IsValid { get; init; }

    /// <summary>Explanation for an invalid hash or a document erased by retention.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }
}

/// <summary>A convenience summary of a document's signing progress, computed by the SDK from its signers.</summary>
public sealed record SigningProgress
{
    /// <summary>Number of signers who have signed.</summary>
    public int Signed { get; init; }

    /// <summary>Total number of signers.</summary>
    public int Total { get; init; }

    /// <summary>Proportion signed, from 0 to 100.</summary>
    public double Percentage { get; init; }

    /// <summary>Number of signers who have not yet signed.</summary>
    public int Pending { get; init; }
}

/// <summary>Options for <c>Documents.UploadWithOptionsAsync</c> (<c>POST /v1/accounts/{account_id}/documents</c>).</summary>
public sealed class UploadDocumentOptions
{
    /// <summary>File under this team at creation. Omit for workspace-wide visibility.</summary>
    public string? TeamId { get; set; }

    /// <summary>Optional case-sensitive Idempotency-Key header, new for each upload. Repeating a call with the same key returns the first document, or 404 if it was deleted. The SDK does not retry.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; set; }
}

/// <summary>
/// Options for creating a document from a template
/// (<c>POST /v1/accounts/{account_id}/templates/{template_id}/documents</c>).
/// </summary>
public sealed class CreateDocumentFromTemplateOptions
{
    /// <summary>Let a signer sign only once they have a signature image. A <c>virtual</c> request otherwise signs without one; certificate signers never need it. Set only at creation.</summary>
    public bool? RequireSignatureImage { get; set; }

    /// <summary>Hide the signers from each other. Paid plans only; not available with a <c>DigitalCertificate</c> signer. Set only at creation.</summary>
    public bool? HideSigners { get; set; }

    /// <summary>Also hide how many signers there are. Requires <see cref="HideSigners"/>. Public verification then returns no signer counts.</summary>
    public bool? HideSignerCount { get; set; }

    /// <summary>File under this team at creation. For a team template, omit this or supply the template's team.</summary>
    public string? TeamId { get; set; }

    /// <summary>Optional nonnegative credit ceiling. Creation above it returns 409 CreditCeilingExceeded without charging.</summary>
    public decimal? MaxTotalCredits { get; set; }

    /// <summary>Optional case-sensitive Idempotency-Key header. Replays return the original document without another charge; the SDK does not retry.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; set; }

    /// <summary>Title for the new document; defaults to the template name.</summary>
    public string? Name { get; set; }

    /// <summary>Optional message sent to signers.</summary>
    public string? Message { get; set; }

    /// <summary>Assignment expiration as an ISO 8601 date or date-time. Omit for no expiration.</summary>
    public string? ExpiresAt { get; set; }

    /// <summary>Unix seconds instead of ExpiresAt. Zero means no expiration.</summary>
    public long? ExpiresAtUnixSeconds { get; set; }

    /// <summary>Editor field values to bake into the generated document.</summary>
    public IReadOnlyList<TemplateEditorField>? EditorFields { get; set; }

    /// <summary>
    /// Tag names to attach. Missing names are created, then merged with the template's default tags.
    /// </summary>
    public IReadOnlyList<string>? Tags { get; set; }
}

/// <summary>A single editor field value to bake into a document generated from a template.</summary>
public sealed class TemplateEditorField
{
    /// <summary>The field identifier, matching the <c>field_id</c> in the template data.</summary>
    public required string FieldId { get; set; }

    /// <summary>Text for the field. Set exactly one of the three values.</summary>
    public string? Value { get; set; }

    /// <summary>Number for the field.</summary>
    public decimal? NumberValue { get; set; }

    /// <summary><see langword="true"/> to tick the field. The API accepts no other boolean.</summary>
    public bool? CheckboxValue { get; set; }
}

/// <summary>
/// Body for <c>PUT /v1/public/documents/{document_id}/send-token</c>, which resends a signer
/// this document's signature request by e-mail with its existing link.
/// </summary>
public sealed class SendDocumentTokenRequest
{
    /// <summary>Required. E-mail address of a signer of the document who has not signed yet and whose turn has come.</summary>
    public required string Recipient { get; set; }

    /// <summary>Required. Delivery channel; <see cref="SendDocumentTokenChannels.Email"/> is the only value the API accepts.</summary>
    public required string Channel { get; set; }
}

/// <summary>Sort order and pagination for <c>GET /v1/documents/{documentId}/activities</c>.</summary>
public sealed class DocumentActivityListParams
{
    /// <summary>Sort by <c>-id</c> (default, newest first) or <c>id</c> (oldest first), or by event name with <c>event</c> or <c>-event</c>.</summary>
    public string? Sort { get; set; }

    /// <summary>1-based page number.</summary>
    public int? Page { get; set; }

    /// <summary>Items per page: 20 by default, at most 50; a larger value answers 50.</summary>
    public int? PerPage { get; set; }
}

/// <summary>Channels accepted by <c>PUT /v1/public/documents/{document_id}/send-token</c>.</summary>
public static class SendDocumentTokenChannels
{
    /// <summary>Email delivery, the only supported channel.</summary>
    public const string Email = "email";
}

/// <summary>Envelope identity expanded on a document read.</summary>
public sealed record DocumentEnvelopeReference
{
    /// <summary>Envelope identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Envelope name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;
}
