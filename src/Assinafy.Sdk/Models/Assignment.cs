using System.Text.Json;
using System.Text.Json.Serialization;
using Assinafy.Sdk.Support;

namespace Assinafy.Sdk.Models;

/// <summary>Workspace contact who reviews a document without signing it.</summary>
public sealed class AssignmentApprover
{
    /// <summary>Existing contact ID.</summary>
    public required string Id { get; set; }

    /// <summary>Email (default) or Whatsapp. WhatsApp notifications incur credits.</summary>
    public string? VerificationMethod { get; set; }
}

/// <summary>Sender replacement for the pending documents returned by the preview.</summary>
public sealed class ReplaceSignerRequest
{
    /// <summary>Exact ordered list from the latest preview.</summary>
    public required IReadOnlyList<string> DocumentIds { get; set; }

    /// <summary>Workspace contact taking over the pending documents.</summary>
    public required string SignerId { get; set; }

    /// <summary>Reason for the replacement, up to 255 characters.</summary>
    public required string Reason { get; set; }

    /// <summary>Maximum invitation credits to spend. Zero permits only free replacements.</summary>
    public decimal? MaxTotalCredits { get; set; }
}

/// <summary>What passes to a new person when a signer hands off or is replaced.</summary>
public sealed record SignerReplacementPreview
{
    /// <summary>Pending documents that change hands together. Send their IDs back in this order.</summary>
    [JsonPropertyName("documents")]
    public IReadOnlyList<SignerReplacementDocument> Documents { get; init; } = [];

    /// <summary>Channels that invite and verify the new person, who needs contact details for each: <c>Email</c> or <c>Whatsapp</c>.</summary>
    [JsonPropertyName("channels")]
    public IReadOnlyList<string> Channels { get; init; } = [];

    /// <summary>Credits the new invitation costs the workspace. Always zero in the signer's own read.</summary>
    [JsonPropertyName("credits")]
    public decimal Credits { get; init; }
}

/// <summary>A pending document listed in a <see cref="SignerReplacementPreview"/>.</summary>
public sealed record SignerReplacementDocument
{
    /// <summary>Document identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Document name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;
}

/// <summary>A signer within an assignment: the base <see cref="Signer"/> plus per-assignment verification, notification, and progress details.</summary>
public sealed record AssignmentSigner : Signer
{
    /// <summary>The notification channel for this request: a single <c>Email</c> or <c>Whatsapp</c> entry, or <see langword="null"/>.</summary>
    [JsonPropertyName("notification_methods")]
    public IReadOnlyList<string>? NotificationMethods { get; init; }

    /// <summary>Whether this signer has signed, or this approver approved; <see langword="null"/> where the route omits it.</summary>
    [JsonPropertyName("completed")]
    public bool? Completed { get; init; }

    /// <summary>Signing order step. Signers in the same step sign in parallel; the next step activates once the previous completes.</summary>
    [JsonPropertyName("step")]
    public int? Step { get; init; }

    /// <summary>Whether the signer has been notified of the signature request.</summary>
    [JsonPropertyName("notified")]
    public bool? Notified { get; init; }

    /// <summary>Per-channel delivery history for this signer (email + WhatsApp), most recent first. Present in account-owner contexts.</summary>
    [JsonPropertyName("notification_history")]
    public IReadOnlyList<NotificationHistoryEntry>? NotificationHistory { get; init; }

    /// <summary>Latest identity-document verification status; <c>InReview</c> holds certification until the account decides the review.</summary>
    [JsonPropertyName("identity_verification_status")]
    public string? IdentityVerificationStatus { get; init; }

    /// <summary><c>approver</c> when the signer reading the document approves instead of signing; otherwise <see langword="null"/>. Only on <see cref="DocumentDetails.CurrentSigner"/>.</summary>
    [JsonPropertyName("role")]
    public string? Role { get; init; }

    /// <summary><see langword="true"/> when the signer reading the document may transfer it with <c>Signing.HandoffAsync</c>; otherwise <see langword="null"/>. Only on <see cref="DocumentDetails.CurrentSigner"/>.</summary>
    [JsonPropertyName("allow_handoff")]
    public bool? AllowHandoff { get; init; }
}

/// <summary>One delivery attempt of a signer notification (email or WhatsApp), returned in <see cref="AssignmentSigner.NotificationHistory"/>.</summary>
public sealed record NotificationHistoryEntry
{
    /// <summary>The notification event/channel (e.g. the notification type dispatched).</summary>
    [JsonPropertyName("event")]
    public string Event { get; init; } = string.Empty;

    /// <summary>Delivery status: <c>sent</c>, <c>delivered</c>, <c>opened</c>, or <c>failed</c>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Provider error code when <see cref="Status"/> is <c>failed</c>, otherwise <see langword="null"/>.</summary>
    [JsonPropertyName("error_code")]
    public string? ErrorCode { get; init; }

    /// <summary>Human-readable error detail when <see cref="Status"/> is <c>failed</c>, otherwise <see langword="null"/>.</summary>
    [JsonPropertyName("error_message")]
    public string? ErrorMessage { get; init; }

    /// <summary>ISO-8601 timestamp of successful delivery, or <see langword="null"/>.</summary>
    [JsonPropertyName("sent_at")]
    public string? SentAt { get; init; }

    /// <summary>ISO-8601 timestamp of the failed attempt, or <see langword="null"/>.</summary>
    [JsonPropertyName("failed_at")]
    public string? FailedAt { get; init; }

    /// <summary>First email delivery, or latest WhatsApp delivery time; available from the notification-history endpoint.</summary>
    [JsonPropertyName("delivered_at")]
    public string? DeliveredAt { get; init; }

    /// <summary>First email open/click, or latest WhatsApp read time. A hint, not proof that a person read the message.</summary>
    [JsonPropertyName("opened_at")]
    public string? OpenedAt { get; init; }
}

/// <summary>A document signer's notification attempts with delivery and open timestamps.</summary>
public sealed record SignerNotificationHistory
{
    /// <summary>Signer identifier.</summary>
    [JsonPropertyName("signer_id")]
    public string SignerId { get; init; } = string.Empty;

    /// <summary>Notification attempts in the order supplied by the API.</summary>
    [JsonPropertyName("notification_history")]
    public IReadOnlyList<NotificationHistoryEntry> NotificationHistory { get; init; } = [];
}

/// <summary>The sender's statement of the capacity in which a document signer signs.</summary>
public sealed record SignerCapacity
{
    /// <summary>Signer identifier.</summary>
    [JsonPropertyName("signer_id")]
    public string SignerId { get; init; } = string.Empty;

    /// <summary>Capacity from <see cref="SignerCapacities"/> set at assignment creation; Sign when none was specified.</summary>
    [JsonPropertyName("sign_as")]
    public string SignAs { get; init; } = string.Empty;
}

/// <summary>Aggregate signing progress for an assignment.</summary>
public sealed record AssignmentSummary
{
    /// <summary>Total number of signers on the assignment.</summary>
    [JsonPropertyName("signer_count")]
    public int SignerCount { get; init; }

    /// <summary>Number of signers who have completed signing.</summary>
    [JsonPropertyName("completed_count")]
    public int CompletedCount { get; init; }

    /// <summary>The assignment's signers.</summary>
    [JsonPropertyName("signers")]
    public IReadOnlyList<AssignmentSigner> Signers { get; init; } = [];
}

/// <summary>A single field placement within an assignment (the <c>collect</c> method): the page, signer, field, and captured value.</summary>
public sealed record AssignmentItem
{
    /// <summary>The assignment item ID.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>The document page this item is placed on.</summary>
    [JsonPropertyName("page")]
    public DocumentPage? Page { get; init; }

    /// <summary>The signer responsible for this item.</summary>
    [JsonPropertyName("signer")]
    public AssignmentSigner? Signer { get; init; }

    /// <summary>The field definition associated with this item, with the name and required flag this document was sent with.</summary>
    [JsonPropertyName("field")]
    public FieldDefinition? Field { get; init; }

    /// <summary>The name this document gave the field, already applied to <see cref="Field"/>; <see langword="null"/> when it uses the field's own name.</summary>
    [JsonPropertyName("field_name")]
    public string? FieldName { get; init; }

    /// <summary>Rendering metadata (position, appearance) for the item.</summary>
    [JsonPropertyName("display_settings")]
    public JsonElement? DisplaySettings { get; init; }

    /// <summary>The captured value, present once the item is completed.</summary>
    [JsonPropertyName("value")]
    public JsonElement? Value { get; init; }

    /// <summary>Whether this item has been filled in / signed.</summary>
    [JsonPropertyName("completed")]
    public bool Completed { get; init; }
}

/// <summary>A signer's invitation recovery or embedding information.</summary>
public sealed record SigningUrl
{
    /// <summary>The signer this URL belongs to.</summary>
    [JsonPropertyName("signer_id")]
    public string SignerId { get; init; } = string.Empty;

    /// <summary>Email invitation recovery page. It grants no document access. Null for WhatsApp-only and embedded signers.</summary>
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    /// <summary>Returns a redacted representation that does not expose the signing link.</summary>
    public override string ToString() => $"{nameof(SigningUrl)} {{ <redacted> }}";

    /// <summary>Whether this signer needs an embed session instead of a signing URL.</summary>
    [JsonPropertyName("embedded")]
    public bool Embedded { get; init; }

}

/// <summary>A request for signers to sign a document, with its signers, collected items, progress summary, and signing links.</summary>
public sealed record Assignment
{
    /// <summary>Resource type discriminator (<c>assignment</c>). Present in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>The assignment ID.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>The document this assignment belongs to, or <see langword="null"/> if the document was deleted.</summary>
    [JsonPropertyName("document_id")]
    public string? DocumentId { get; init; }

    /// <summary>ISO-8601 date-time when the assignment was created.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>Email address of the user who sent the document, or <see langword="null"/> once that user has deleted their account.</summary>
    [JsonPropertyName("sender_email")]
    public string? SenderEmail { get; init; }

    /// <summary>Assignment method — one of <see cref="AssignmentMethods"/> (<c>virtual</c> or <c>collect</c>).</summary>
    [JsonPropertyName("method")]
    public string? Method { get; init; }

    /// <summary>Expiration as an ISO-8601 date-time string, or <see langword="null"/> when the assignment never expires.</summary>
    [JsonPropertyName("expires_at")]
    public string? ExpiresAt { get; init; }

    /// <summary>Message included in the invitation sent to signers, or <see langword="null"/>.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>The signers requested to sign the document.</summary>
    [JsonPropertyName("signers")]
    public IReadOnlyList<AssignmentSigner> Signers { get; init; } = [];

    /// <summary><see langword="true"/> when the signers are hidden from each other; otherwise <see langword="null"/>. A signer's code then reads only their own entries.</summary>
    [JsonPropertyName("hide_signers")]
    public bool? HideSigners { get; init; }

    /// <summary><see langword="true"/> when the number of signers is hidden too; otherwise <see langword="null"/>. A signer's code then reads a summary that counts only them.</summary>
    [JsonPropertyName("hide_signer_count")]
    public bool? HideSignerCount { get; init; }

    /// <summary>Signers who only receive a copy of the document; they are not asked to sign.</summary>
    [JsonPropertyName("copy_receivers")]
    public IReadOnlyList<Signer> CopyReceivers { get; init; } = [];

    /// <summary>Field placements collected on the document (the <c>collect</c> method).</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<AssignmentItem> Items { get; init; } = [];

    /// <summary>Aggregate signing progress for the assignment.</summary>
    [JsonPropertyName("summary")]
    public AssignmentSummary? Summary { get; init; }

    /// <summary>Invitation recovery records for eligible signers. Omitted on read-only access.</summary>
    [JsonPropertyName("signing_urls")]
    public IReadOnlyList<SigningUrl> SigningUrls { get; init; } = [];
}

/// <summary>Allowed values for an assignment's <c>method</c> (see <see cref="CreateAssignmentRequest.Method"/>).</summary>
public static class AssignmentMethods
{
    /// <summary>Signers are notified and sign remotely at their own convenience (the common flow).</summary>
    public const string Virtual = "virtual";

    /// <summary>Field values are collected in-session against explicit page/field placements (requires <see cref="CreateAssignmentRequest.Entries"/>).</summary>
    public const string Collect = "collect";
}

/// <summary>
/// Allowed verification and notification channel values. <c>Email</c> and <c>Whatsapp</c> may be
/// used for either purpose; <c>DigitalCertificate</c> and <c>IdDocumentFaceMatchBasic</c> are verification methods only. The API expects
/// these values capitalized. <c>Whatsapp</c> incurs an additional cost and is paid-only.
/// </summary>
public static class SignerChannels
{
    /// <summary>Email channel (the default when unset).</summary>
    public const string Email = "Email";

    /// <summary>WhatsApp channel (paid subscriptions only; additional cost).</summary>
    public const string Whatsapp = "Whatsapp";

    /// <summary>ICP-Brasil digital-certificate verification.</summary>
    public const string DigitalCertificate = "DigitalCertificate";

    /// <summary>Government ID, face match, and liveness verification. Requires the account feature and a valid signer CPF; priced per signer, plus one Email or Whatsapp notification.</summary>
    public const string IdDocumentFaceMatchBasic = "IdDocumentFaceMatchBasic";
}

/// <summary>Allowed values for automatic assignment and envelope reminders.</summary>
public static class ReminderCadences
{
    /// <summary>Send an automatic e-mail reminder each eligible weekday.</summary>
    public const string Daily = "daily";

    /// <summary>Send an automatic e-mail reminder weekly.</summary>
    public const string Weekly = "weekly";
}

/// <summary>
/// Allowed values for a signer's <c>sign_as</c> capacity (see <see cref="SignerRef.SignAs"/>). Any value
/// other than <c>Sign</c> prints on the signer's row of the certificate page as the sender's statement.
/// Values are matched exactly; anything else answers 400.
/// </summary>
public static class SignerCapacities
{
    /// <summary>Plain signing; the default when no capacity is sent.</summary>
    public const string Sign = "Sign";

    /// <summary>Signs to approve.</summary>
    public const string Approve = "Approve";

    /// <summary>Signs to acknowledge.</summary>
    public const string Acknowledge = "Acknowledge";

    /// <summary>Signs as a party.</summary>
    public const string Party = "Party";

    /// <summary>Signs as a witness.</summary>
    public const string Witness = "Witness";

    /// <summary>Signs as an intervening party.</summary>
    public const string Intervening = "Intervening";

    /// <summary>Signs to acknowledge receipt.</summary>
    public const string Receipt = "Receipt";

    /// <summary>Signs as issuer, endorser or guarantor.</summary>
    public const string IssuerEndorserGuarantor = "IssuerEndorserGuarantor";

    /// <summary>Signs as issuer, endorser, guarantor or surety.</summary>
    public const string IssuerEndorserGuarantorSurety = "IssuerEndorserGuarantorSurety";

    /// <summary>Signs as a surety.</summary>
    public const string Surety = "Surety";

    /// <summary>Signs as a party and surety.</summary>
    public const string PartySurety = "PartySurety";

    /// <summary>Signs as a joint debtor.</summary>
    public const string JointDebtor = "JointDebtor";

    /// <summary>Signs as a party and joint debtor.</summary>
    public const string PartyJointDebtor = "PartyJointDebtor";

    /// <summary>Signs as the contracting party.</summary>
    public const string ContractingParty = "ContractingParty";

    /// <summary>Signs as the contracted party.</summary>
    public const string ContractedParty = "ContractedParty";

    /// <summary>Signs as the landlord.</summary>
    public const string Landlord = "Landlord";

    /// <summary>Signs as the tenant.</summary>
    public const string Tenant = "Tenant";

    /// <summary>Signs as the buyer.</summary>
    public const string Buyer = "Buyer";

    /// <summary>Signs as the seller.</summary>
    public const string Seller = "Seller";

    /// <summary>Signs as an attorney-in-fact.</summary>
    public const string AttorneyInFact = "AttorneyInFact";

    /// <summary>Signs as a legal representative.</summary>
    public const string LegalRepresentative = "LegalRepresentative";

    /// <summary>Signs as the employer.</summary>
    public const string Employer = "Employer";

    /// <summary>Signs as the employee.</summary>
    public const string Employee = "Employee";
}

/// <summary>
/// Reference to an existing signer to include in a <see cref="CreateAssignmentRequest"/>, with
/// optional per-signer verification, notification, and ordering settings. A bare signer-ID string
/// converts implicitly to a <see cref="SignerRef"/>.
/// </summary>
public sealed class SignerRef
{
    /// <summary>Existing contact ID. Repeat the exact ID only for two distinct explicit capacities with matching channels, step and embedding. Optional for estimates.</summary>
    public string? Id { get; set; }

    /// <summary>Capacity from <see cref="SignerCapacities"/>, printed on the certificate page as the sender's statement. Null means Sign. Matched exactly; anything else answers 400. Fixed at assignment creation.</summary>
    public string? SignAs { get; set; }

    /// <summary>Verification method from <see cref="SignerChannels"/>. Inferred from the notification method when omitted; defaults to <c>Email</c> when neither is specified. <c>DigitalCertificate</c> requires a <c>virtual</c> assignment.</summary>
    public string? VerificationMethod { get; set; }

    /// <summary>Exactly one notification channel: <c>Email</c> or <c>Whatsapp</c>, compatible with the verification method. Inferred from verification when omitted; defaults to <c>Email</c> when neither is specified.</summary>
    public string[]? NotificationMethods { get; set; }

    /// <summary>Use short-lived iframe sessions instead of returning a signing URL. Requires the Embed feature and Email or Whatsapp verification.</summary>
    public bool? Embedded { get; set; }

    /// <summary>Signing-order step. Signers sharing a step sign in parallel; a digital-certificate signer must be alone in its step. The next step activates once the previous completes. Omit for all-at-once signing.</summary>
    public int? Step { get; set; }

    /// <summary>Creates a <see cref="SignerRef"/> from a bare signer ID, leaving verification and notification settings to the API defaults.</summary>
    /// <param name="id">ID of the existing signer.</param>
    /// <returns>A signer reference containing <paramref name="id"/>.</returns>
    public static implicit operator SignerRef(string id) => new() { Id = id };
}

/// <summary>Optional sorting and pagination for <c>Assignments.ListAsync</c> (<c>GET /assignments</c>).</summary>
public sealed class AssignmentListParams
{
    /// <summary>Workspace ID when not passed directly to ListAsync. Falls back to the client's configured default; an OAuth token can supply its bound workspace when omitted.</summary>
    public string? AccountId { get; set; }

    /// <summary>Sort by <c>created_at</c> (default), <c>expires_at</c>, or <c>id</c>; prefix with <c>-</c> for descending order. Unknown values are ignored by the API.</summary>
    public string? Sort { get; set; }

    /// <summary>1-based page number.</summary>
    public int? Page { get; set; }

    /// <summary>Items per page (API default is 20).</summary>
    public int? PerPage { get; set; }
}

/// <summary>Body for <c>POST /v1/documents/{documentId}/assignments</c> (create assignment / request signatures).</summary>
public sealed class CreateAssignmentRequest
{
    /// <summary>Optional case-sensitive Idempotency-Key header, new for each assignment to create. Repeating a call with the same key returns what the first call created. Estimates ignore it and scheduled sends reject it. The SDK does not retry.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; set; }

    /// <summary>Let a signer sign only once they have a signature image. A <c>virtual</c> request otherwise signs without one; certificate signers never need it. Set only at creation.</summary>
    public bool? RequireSignatureImage { get; set; }

    /// <summary>Hide the signers from each other, in what they read, in the messages they receive and in their certified copies. Paid plans only; not available with a <c>DigitalCertificate</c> signer. Set only at creation.</summary>
    public bool? HideSigners { get; set; }

    /// <summary>Also hide how many signers there are. Requires <see cref="HideSigners"/>. Public verification then returns no signer counts.</summary>
    public bool? HideSignerCount { get; set; }

    /// <summary>Allow a verified Email or Whatsapp signer to transfer pending documents once. Paid plans charge the original invitation rates.</summary>
    public bool? AllowHandoff { get; set; }

    /// <summary>Distinct workspace contacts who must all approve before signing starts. Paid plans only.</summary>
    public IReadOnlyList<AssignmentApprover>? Approvers { get; set; }

    /// <summary>Require every signer to scroll to the end before signing. Set only at assignment creation.</summary>
    public bool? RequireScrollToEnd { get; set; }

    /// <summary>Maximum credits this call may spend; zero permits only free operations. The API refuses a higher cost with 409 CreditCeilingExceeded without charging.</summary>
    public decimal? MaxTotalCredits { get; set; }

    /// <summary>Assignment method — one of <see cref="AssignmentMethods"/> (<c>virtual</c> to sign without input fields, or <c>collect</c> to place input fields on specific pages). <c>DigitalCertificate</c> signers require <c>virtual</c>.</summary>
    public string? Method { get; set; }

    /// <summary>Signers to request, each with optional per-signer verification/notification/step settings. Required for virtual, estimates and scheduled sends. Immediate collect requests can infer signers from placed fields. Takes precedence over <see cref="SignerIds"/>.</summary>
    public List<SignerRef>? Signers { get; set; }

    /// <summary>Convenience shortcut for supplying signer IDs with default settings, used only when <see cref="Signers"/> is empty.</summary>
    public string[]? SignerIds { get; set; }

    /// <summary>Text included in the invitation sent to signers.</summary>
    public string? Message { get; set; }

    /// <summary>ISO 8601 date or date-time. Dates alone expire at 23:59 UTC. Omit for no expiration.</summary>
    public string? ExpiresAt { get; set; }

    /// <summary>Unix seconds instead of ExpiresAt. Zero clears expiration. The latest allowed instant is 2106-02-07T06:28:15Z.</summary>
    public long? ExpiresAtUnixSeconds { get; set; }

    /// <summary>Automatic e-mail reminder cadence: <see cref="ReminderCadences.Daily"/>, <see cref="ReminderCadences.Weekly"/>, or <see langword="null"/> for none.</summary>
    public string? Reminder { get; set; }

    /// <summary>Signer IDs that only receive a copy of the document.</summary>
    public string[]? CopyReceivers { get; set; }

    /// <summary>Field placements per page. Required for the <c>collect</c> method.</summary>
    public IReadOnlyList<AssignmentEntry>? Entries { get; set; }
}

/// <summary>A page's field placements for a <c>collect</c> assignment (see <see cref="CreateAssignmentRequest.Entries"/>).</summary>
public sealed class AssignmentEntry
{
    /// <summary>The ID of the page the fields are placed on.</summary>
    public required string PageId { get; set; }

    /// <summary>The field placements on this page.</summary>
    public required IReadOnlyList<AssignmentEntryField> Fields { get; set; }
}

/// <summary>
/// Placement rectangle for a collect field. Coordinates use the document page's 150-DPI image
/// coordinate system and are measured from its upper-left corner.
/// </summary>
public sealed class DisplaySettings
{
    /// <summary>Horizontal distance from the page's left edge, in pixels.</summary>
    [JsonPropertyName("left")]
    public required double Left { get; set; }

    /// <summary>Vertical distance from the page's top edge, in pixels.</summary>
    [JsonPropertyName("top")]
    public required double Top { get; set; }

    /// <summary>Positive rectangle width, in pixels.</summary>
    [JsonPropertyName("width")]
    public required double Width { get; set; }

    /// <summary>Positive rectangle height, in pixels.</summary>
    [JsonPropertyName("height")]
    public required double Height { get; set; }

    /// <summary>Positive font size in the page-image coordinate system.</summary>
    [JsonPropertyName("fontSize")]
    public required double FontSize { get; set; }

    /// <summary>Optional font-family presentation metadata.</summary>
    [JsonPropertyName("fontFamily")]
    public string? FontFamily { get; set; }

    /// <summary>Optional CSS-compatible background color.</summary>
    [JsonPropertyName("backgroundColor")]
    public string? BackgroundColor { get; set; }
}

/// <summary>A single field placement on a page, tying a signer to a field.</summary>
public sealed class AssignmentEntryField
{
    /// <summary>Name shown for the field on this document, up to 255 characters without HTML. Null uses the field's own name. Ignored for signature, initial and signature-date fields.</summary>
    public string? FieldName { get; set; }

    /// <summary>Whether this document requires the field, overriding the field definition. Null uses the definition. Signature, initial and signature-date fields are always required.</summary>
    public bool? FieldRequired { get; set; }

    /// <summary>For a contact signing twice, the capacity this field belongs to. Each capacity needs a field. See <see cref="SignerCapacities"/>.</summary>
    public string? SignAs { get; set; }

    /// <summary>The signer responsible for filling this field.</summary>
    public required string SignerId { get; set; }

    /// <summary>The field to place, matching a field ID in the document/template.</summary>
    public required string FieldId { get; set; }

    /// <summary>Placement and display settings using the API's required <c>left</c>, <c>top</c>, <c>width</c>, <c>height</c>, and <c>fontSize</c> values.</summary>
    public DisplaySettings? DisplaySettings { get; set; }
}

/// <summary>Cost breakdown for creating an assignment plus the account's current balances, returned by the estimate-cost endpoint.</summary>
public sealed record AssignmentCostEstimate
{
    /// <summary>Documents consumed from the plan allowance (always 1).</summary>
    [JsonPropertyName("documents")]
    public int Documents { get; init; }

    /// <summary>Credits for notifications, digital-certificate signatures, and identity checks; excludes any extra-document cost.</summary>
    [JsonPropertyName("credits")]
    public decimal Credits { get; init; }

    /// <summary><see langword="true"/> when the plan's document allowance is exhausted and an extra document is charged from credits.</summary>
    [JsonPropertyName("needs_extra_document")]
    public bool NeedsExtraDocument { get; init; }

    /// <summary>Credits charged for the extra document when <see cref="NeedsExtraDocument"/> is <see langword="true"/>.</summary>
    [JsonPropertyName("extra_document_cost")]
    public decimal ExtraDocumentCost { get; init; }

    /// <summary>Total credits required for the assignment: the breakdown costs plus any extra-document cost.</summary>
    [JsonPropertyName("total_credits")]
    public decimal TotalCredits { get; init; }

    /// <summary>Per-line-item cost breakdown.</summary>
    [JsonPropertyName("breakdown")]
    public IReadOnlyList<CostBreakdownItem> Breakdown { get; init; } = [];

    /// <summary>The account's remaining document balance, or null when unlimited.</summary>
    [JsonPropertyName("document_balance")]
    public decimal? AvailableDocumentBalance { get; init; }

    /// <summary>Compatibility balance, returning zero when unlimited. Use AvailableDocumentBalance to distinguish unlimited from exhausted.</summary>
    [JsonIgnore]
    public decimal DocumentBalance
    {
        get => AvailableDocumentBalance ?? 0;
        init => AvailableDocumentBalance = value;
    }

    /// <summary>The account's remaining credit balance, or null when unlimited.</summary>
    [JsonPropertyName("credit_balance")]
    public decimal? AvailableCreditBalance { get; init; }

    /// <summary>Compatibility balance, returning zero when unlimited. Use AvailableCreditBalance to distinguish unlimited from exhausted.</summary>
    [JsonIgnore]
    public decimal CreditBalance
    {
        get => AvailableCreditBalance ?? 0;
        init => AvailableCreditBalance = value;
    }

    /// <summary>Whether the account has enough documents and credits to create the assignment.</summary>
    [JsonPropertyName("has_sufficient_resources")]
    public bool HasSufficientResources { get; init; }

    /// <summary>Reason resources are insufficient (e.g. <c>PendingPayment</c>, <c>InsufficientDocuments</c>, <c>InsufficientCredits</c>), or <see langword="null"/> when the request can proceed.</summary>
    [JsonPropertyName("blocking_reason")]
    public string? BlockingReason { get; init; }

    /// <summary>Human-readable explanation accompanying the estimate, or <see langword="null"/>.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }
}

/// <summary>Result of resending a signature-request notification to a signer.</summary>
public sealed record ResendNotificationResult
{
    /// <summary>Whether the notification was sent.</summary>
    [JsonPropertyName("is_sent")]
    public bool IsSent { get; init; }

    /// <summary>The document the signature request belongs to.</summary>
    [JsonPropertyName("document_id")]
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The signer the request was resent to.</summary>
    [JsonPropertyName("signer_id")]
    public string SignerId { get; init; } = string.Empty;
}

/// <summary>
/// Cost estimate for resending a signature request: total credits, their breakdown, the available
/// credit balance, and whether it is sufficient. A reminder consumes no document.
/// </summary>
public sealed record ResendCostEstimate
{
    /// <summary>Documents consumed from the plan allowance.</summary>
    [JsonPropertyName("documents")]
    [Obsolete("A reminder consumes no document; this is never returned.")]
    public int Documents { get; init; }

    /// <summary>Total notification credits needed.</summary>
    [JsonPropertyName("credits")]
    [Obsolete("Never returned for a reminder; use Total.")]
    public decimal Credits { get; init; }

    /// <summary>Whether an extra document must be charged from credits.</summary>
    [JsonPropertyName("needs_extra_document")]
    [Obsolete("A reminder consumes no document; this is never returned.")]
    public bool NeedsExtraDocument { get; init; }

    /// <summary>Credits charged for an extra document.</summary>
    [JsonPropertyName("extra_document_cost")]
    [Obsolete("A reminder consumes no document; this is never returned.")]
    public decimal ExtraDocumentCost { get; init; }

    /// <summary>Total credits required.</summary>
    [JsonPropertyName("total_credits")]
    [Obsolete("Never returned for a reminder; use Total.")]
    public decimal TotalCredits { get; init; }

    /// <summary>Total credits needed for the reminder, equal to the sum of the breakdown costs.</summary>
    [JsonPropertyName("total")]
    public decimal Total { get; init; }

    /// <summary>Per-line-item cost breakdown.</summary>
    [JsonPropertyName("breakdown")]
    public IReadOnlyList<CostBreakdownItem> Breakdown { get; init; } = [];

    /// <summary>The account's current document balance.</summary>
    [JsonPropertyName("document_balance")]
    [Obsolete("A reminder consumes no document; use AvailableCreditBalance.")]
    public decimal DocumentBalance { get; init; }

    /// <summary>The account's available credits, or <see langword="null"/> when credits are unlimited or the balance is not reported.</summary>
    [JsonPropertyName("credit_balance")]
    public decimal? AvailableCreditBalance { get; init; }

    /// <summary>Compatibility credit balance, returning zero when credits are unlimited or not reported. Use <see cref="AvailableCreditBalance"/> to distinguish these from an exhausted balance.</summary>
    [JsonIgnore]
    public decimal CreditBalance
    {
        get => AvailableCreditBalance ?? 0;
        init => AvailableCreditBalance = value;
    }

    /// <summary>Whether the account has enough documents and credits.</summary>
    [JsonPropertyName("has_sufficient_resources")]
    [Obsolete("Never returned for a reminder; use HasSufficientCredits.")]
    public bool HasSufficientResources { get; init; }

    /// <summary>Whether the account has enough credits for the reminder, including unlimited-credit plans.</summary>
    [JsonPropertyName("has_sufficient_credits")]
    public bool HasSufficientCredits { get; init; }

    /// <summary>Machine-readable reason resources are insufficient, or <see langword="null"/>.</summary>
    [JsonPropertyName("blocking_reason")]
    [Obsolete("Never returned for a reminder; use HasSufficientCredits.")]
    public string? BlockingReason { get; init; }

    /// <summary>Human-readable explanation accompanying the estimate, or <see langword="null"/>.</summary>
    [JsonPropertyName("message")]
    [Obsolete("Never returned for a reminder; use HasSufficientCredits.")]
    public string? Message { get; init; }
}

/// <summary>A single line item within a cost breakdown.</summary>
public sealed record CostBreakdownItem
{
    /// <summary>Machine-readable code identifying the charge.</summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>Human-readable name of the charge.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Total cost of this line item, in credits.</summary>
    [JsonPropertyName("cost")]
    public decimal Cost { get; init; }

    /// <summary>Integer number of units charged, or <see langword="null"/> when omitted.</summary>
    [JsonPropertyName("quantity")]
    public int? Quantity { get; init; }

    /// <summary>Cost per unit, in credits, or <see langword="null"/>.</summary>
    [JsonPropertyName("unit_cost")]
    public decimal? UnitCost { get; init; }
}

/// <summary>A rendered WhatsApp notification sent for an assignment, split into header/body/buttons as the signer would see it.</summary>
public sealed record WhatsAppNotification
{
    /// <summary>Unix-epoch timestamp (seconds) when the message was sent, converted from the API's ISO-8601 timestamp. Legacy numeric timestamps are also accepted.</summary>
    [JsonPropertyName("sent_at")]
    [JsonConverter(typeof(UnixSecondsJsonConverter))]
    public long SentAt { get; init; }

    /// <summary>The rendered message header text.</summary>
    [JsonPropertyName("header")]
    public string Header { get; init; } = string.Empty;

    /// <summary>The rendered message body text, which can carry a verification code. Do not log it.</summary>
    [JsonPropertyName("body")]
    public string Body { get; init; } = string.Empty;

    /// <summary>The interactive buttons shown with the message.</summary>
    [JsonPropertyName("buttons")]
    public IReadOnlyList<WhatsAppNotificationButton> Buttons { get; init; } = [];

    /// <summary>Recipient phone number in E.164 format.</summary>
    [JsonPropertyName("phone_number")]
    public string PhoneNumber { get; init; } = string.Empty;

    /// <summary>The signer the message was sent to.</summary>
    [JsonPropertyName("signer_id")]
    public string SignerId { get; init; } = string.Empty;

    /// <summary>Returns a redacted representation that does not expose the verification code in the message.</summary>
    public override string ToString() => $"{nameof(WhatsAppNotification)} {{ <redacted> }}";
}

/// <summary>An interactive button within a <see cref="WhatsAppNotification"/>.</summary>
public sealed record WhatsAppNotificationButton
{
    /// <summary>The button label shown to the signer.</summary>
    [JsonPropertyName("text")]
    public string Text { get; init; } = string.Empty;

    /// <summary>The link the button opens, or <see langword="null"/>. It can carry signer access or verification codes; never log it.</summary>
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    /// <summary>Returns a redacted representation that does not expose embedded access or verification codes.</summary>
    public override string ToString() => $"{nameof(WhatsAppNotificationButton)} {{ <redacted> }}";
}

/// <summary>Maps a signer to a template role by existing ID or email when creating a document from a template.</summary>
public sealed class TemplateSigner
{
    /// <summary>Capacity for this role on the certificate page. Ignored for copy receivers. See <see cref="SignerCapacities"/>.</summary>
    public string? SignAs { get; set; }

    /// <summary>The template role ID this signer fills.</summary>
    public required string RoleId { get; set; }

    /// <summary>
    /// ID of the existing signer to assign to the role. Takes precedence over <see cref="Email"/>;
    /// supply either ID or email when creating a document. Omitted when estimating its cost.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>Used without <see cref="Id"/> to reuse the account's signer with this email, or create one with <see cref="Name"/>.</summary>
    public string? Email { get; set; }

    /// <summary>Full name for a signer created from <see cref="Email"/>.</summary>
    public string? Name { get; set; }

    /// <summary>WhatsApp phone number for a signer created from <see cref="Email"/>.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }

    /// <summary>Verification method from <see cref="SignerChannels"/>. If set without <see cref="NotificationMethods"/>, the template route infers the notification method. <c>DigitalCertificate</c> cannot be used when the template has placed fields, because that produces a <c>collect</c> assignment.</summary>
    public string? VerificationMethod { get; set; }

    /// <summary>The notification channel for the template signer: <c>Email</c> or <c>Whatsapp</c>. If set without <see cref="VerificationMethod"/>, the API infers the verification method.</summary>
    public string[]? NotificationMethods { get; set; }

    /// <summary>Use short-lived iframe sessions instead of returning a signing URL. Requires the Embed feature and Email or Whatsapp verification.</summary>
    public bool? Embedded { get; set; }

    /// <summary>Signing-order step. If supplied for any signer role, supply it for all, forming a contiguous sequence from one. Signers sharing a step sign in parallel; a digital-certificate signer must be alone in its step. Copy receivers ignore this value.</summary>
    public int? Step { get; set; }
}
