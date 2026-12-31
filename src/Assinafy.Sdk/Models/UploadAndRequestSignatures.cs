using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>A signer to create for the <c>UploadAndRequestSignatures</c> convenience flow.</summary>
public sealed class UploadAndRequestSignaturesSigner
{
    /// <summary>The signer's full name (required).</summary>
    public required string FullName { get; set; }

    /// <summary>The signer's email address; required when verifying or notifying by <c>Email</c>.</summary>
    public string? Email { get; set; }

    /// <summary>CPF or CNPJ for digital-certificate signing; a valid CPF is required for identity-document and face-match verification.</summary>
    public string? GovernmentId { get; set; }

    /// <summary>The signer's WhatsApp phone number; required when verifying or notifying by <c>Whatsapp</c>.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }

    /// <summary>Optional per-signer verification method from <see cref="SignerChannels"/>. <c>DigitalCertificate</c> requires <see cref="AssignmentMethods.Virtual"/>.</summary>
    public string? VerificationMethod { get; set; }

    /// <summary>Exactly one optional notification channel: <c>Email</c> or <c>Whatsapp</c>, compatible with the verification method. The API infers the omitted side.</summary>
    public string[]? NotificationMethods { get; set; }

    /// <summary>Optional signing-order step for this signer (see <see cref="SignerRef.Step"/>).</summary>
    public int? Step { get; set; }

    /// <summary>Request embedded signing for this signer; requires the Embed plan feature.</summary>
    public bool? Embedded { get; set; }

    /// <summary>Optional signing capacity; see <see cref="SignerRef.SignAs"/>.</summary>
    public string? SignAs { get; set; }
}

/// <summary>
/// Options for the <c>UploadAndRequestSignatures</c> convenience flow, which uploads a file,
/// creates the signers, and opens an assignment in a single call.
/// </summary>
public sealed class UploadAndRequestSignaturesOptions
{
    /// <summary>Let a signer sign only once they have a signature image. A <c>virtual</c> request otherwise signs without one; certificate signers never need it. Set only at creation.</summary>
    public bool? RequireSignatureImage { get; set; }

    /// <summary>Hide the signers from each other. Paid plans only; not available with a <c>DigitalCertificate</c> signer. Set only at creation.</summary>
    public bool? HideSigners { get; set; }

    /// <summary>Also hide how many signers there are. Requires <see cref="HideSigners"/>. Public verification then returns no signer counts.</summary>
    public bool? HideSignerCount { get; set; }

    /// <summary>Allow a verified Email or Whatsapp signer to transfer pending documents once. Paid plans charge the original invitation rates.</summary>
    public bool? AllowHandoff { get; set; }

    /// <summary>Distinct workspace contacts who must all approve before signing starts. Paid plans only.</summary>
    public IReadOnlyList<AssignmentApprover>? Approvers { get; set; }

    /// <summary>Require every signer to scroll to the end before signing. Set only at assignment creation.</summary>
    public bool? RequireScrollToEnd { get; set; }

    /// <summary>File under this team at creation. Omit for workspace-wide visibility.</summary>
    public string? TeamId { get; set; }

    /// <summary>Maximum credits for assignment creation; zero permits only free operations. Uploads and signer creation still precede this check.</summary>
    public decimal? MaxTotalCredits { get; set; }

    /// <summary>The file content to upload (required).</summary>
    public required Stream FileStream { get; set; }

    /// <summary>The uploaded file's name (required).</summary>
    public required string FileName { get; set; }

    /// <summary>The signers to create for the assignment; at least one is required.</summary>
    public required IReadOnlyList<UploadAndRequestSignaturesSigner> Signers { get; set; }

    /// <summary>When <see langword="true"/> (the default), waits for the document to reach <c>metadata_ready</c> before creating the assignment.</summary>
    public bool? WaitForReady { get; set; }

    /// <summary>Assignment method to create. Defaults to <c>virtual</c> when not set. <c>DigitalCertificate</c> signers require <c>virtual</c>.</summary>
    public string? Method { get; set; }

    /// <summary>Optional message sent to signers.</summary>
    public string? Message { get; set; }

    /// <summary>Optional assignment expiration as an ISO-8601 date-time string; no expiration by default.</summary>
    public string? ExpiresAt { get; set; }

    /// <summary>Automatic e-mail reminder cadence: <see cref="ReminderCadences.Daily"/>, <see cref="ReminderCadences.Weekly"/>, or <see langword="null"/> for none.</summary>
    public string? Reminder { get; set; }

    /// <summary>Optional existing signer IDs that receive a copy of the assignment.</summary>
    public string[]? CopyReceivers { get; set; }

    /// <summary>Field placements required when <see cref="Method"/> is <see cref="AssignmentMethods.Collect"/>.</summary>
    public IReadOnlyList<AssignmentEntry>? Entries { get; set; }

    /// <summary>
    /// Creates field placements from the newly created signer IDs, in the same order as
    /// <see cref="Signers"/>. Use this instead of <see cref="Entries"/> when collect entries
    /// must reference those IDs; the callback must return at least one entry.
    /// It runs before the upload, so the new document's page IDs are not available to it.
    /// </summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<AssignmentEntry>>? EntriesFactory { get; set; }

    /// <summary>Optional workspace account ID for this call; overrides the client's default account.</summary>
    public string? AccountId { get; set; }
}

/// <summary>Result of the <c>UploadAndRequestSignatures</c> convenience flow.</summary>
public sealed class UploadAndRequestSignaturesResult
{
    /// <summary>The document returned by readiness polling, or the upload response when waiting is disabled. Fetch it again for its state after the assignment was created.</summary>
    public required DocumentDetails Document { get; init; }

    /// <summary>The signature request (assignment) created for the document.</summary>
    public required Assignment Assignment { get; init; }

    /// <summary>The IDs of the signers created for the assignment.</summary>
    public required IReadOnlyList<string> SignerIds { get; init; }
}
