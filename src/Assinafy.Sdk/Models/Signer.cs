using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>A signing party belonging to a workspace account.</summary>
public record Signer
{
    /// <summary>Preferred message language, or null until chosen.</summary>
    [JsonPropertyName("language")]
    public string? Language { get; init; }

    /// <summary>Resource type marker; present in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Unique signer identifier; empty in the result of <c>Signers.AcceptTermsAsync</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Signer's full name.</summary>
    [JsonPropertyName("full_name")]
    public string FullName { get; init; } = string.Empty;

    /// <summary>Signer's email address, or <see langword="null"/> when not set.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>Government-issued identity number, or <see langword="null"/> when not set.</summary>
    [JsonPropertyName("government_id")]
    public string? GovernmentId { get; init; }

    /// <summary>Signer's WhatsApp number in E.164 format (normalized on save), or <see langword="null"/> when not set.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; init; }

    /// <summary>Whether the signer has accepted the terms of use.</summary>
    [JsonPropertyName("has_accepted_terms")]
    public bool HasAcceptedTerms { get; init; }

    /// <summary>Whether the signer has a saved signature image stored (returned by <c>GET /signers/self</c>), or <see langword="null"/> on endpoints that do not return the flag.</summary>
    [JsonPropertyName("has_signature")]
    public bool? HasSignature { get; init; }

    /// <summary>Whether the signer has a saved initials image stored (returned by <c>GET /signers/self</c>), or <see langword="null"/> on endpoints that do not return the flag.</summary>
    [JsonPropertyName("has_initial")]
    public bool? HasInitial { get; init; }

    /// <summary>
    /// Whether the signer opted to reuse their saved signature/initials in future processes,
    /// returned by <c>GET /signers/self</c>. When <see langword="false"/>, clients should not
    /// pre-render the saved image even if <see cref="HasSignature"/>/<see cref="HasInitial"/> is
    /// <see langword="true"/>. <see langword="null"/> on endpoints that do not return the flag.
    /// </summary>
    [JsonPropertyName("is_signature_reusable")]
    public bool? IsSignatureReusable { get; init; }

    /// <summary>Verification method for the current signature request, returned by <c>GET /signers/self</c>; see <see cref="SignerChannels"/>. Other signer responses may omit it.</summary>
    [JsonPropertyName("verification_method")]
    public string? VerificationMethod { get; init; }
}

/// <summary>Body for <c>POST /accounts/{account_id}/signers</c>.</summary>
public sealed class CreateSignerRequest
{
    /// <summary>Optional case-sensitive Idempotency-Key header, new for each contact to create. Repeating a call with the same key returns what the first call created. The SDK does not retry.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; set; }

    /// <summary>Signer's full name. Required.</summary>
    public required string FullName { get; set; }

    /// <summary>Signer's email address, or <see langword="null"/> to omit.</summary>
    public string? Email { get; set; }

    /// <summary>Signer's CPF (11 digits) or CNPJ (14 characters, which may be alphanumeric); formatting is accepted and normalized on save. Required for <c>DigitalCertificate</c> verification; <c>IdDocumentFaceMatchBasic</c> requires a valid CPF. <see langword="null"/> to omit.</summary>
    public string? GovernmentId { get; set; }

    /// <summary>Signer's WhatsApp number in E.164 format (normalized on save), or <see langword="null"/> to omit.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }
}

/// <summary>Body for <c>PUT /accounts/{account_id}/signers/{signer_id}</c>.</summary>
public sealed class UpdateSignerRequest
{
    /// <summary>When a changed e-mail or WhatsApp number replaces an earlier one, stop the no-code signing links already sent there (<c>DigitalCertificate</c> and <c>IdDocumentFaceMatchBasic</c>). Nothing is sent: resend the request to deliver the new links. Cannot be combined with <see cref="ClearEmail"/> or <see cref="ClearWhatsAppPhoneNumber"/>.</summary>
    public bool? CancelPreviousLinks { get; set; }

    /// <summary>Clear the stored email address. Cannot be combined with <see cref="Email"/>.</summary>
    [JsonIgnore]
    public bool ClearEmail { get; set; }

    /// <summary>Clear the stored CPF/CNPJ. Cannot be combined with <see cref="GovernmentId"/>.</summary>
    [JsonIgnore]
    public bool ClearGovernmentId { get; set; }

    /// <summary>Clear the stored WhatsApp number. Cannot be combined with <see cref="WhatsAppPhoneNumber"/>.</summary>
    [JsonIgnore]
    public bool ClearWhatsAppPhoneNumber { get; set; }

    /// <summary>New full name, or <see langword="null"/> to leave unchanged.</summary>
    public string? FullName { get; set; }

    /// <summary>New email address, or <see langword="null"/> to leave unchanged. Cannot be changed while the signer has verified email on an in-flight (not yet certificated) document.</summary>
    public string? Email { get; set; }

    /// <summary>New CPF (11 digits) or CNPJ (14 characters, which may be alphanumeric); formatting is accepted and normalized on save. Required for <c>DigitalCertificate</c> verification; <c>IdDocumentFaceMatchBasic</c> requires a valid CPF. <see langword="null"/> to leave unchanged.</summary>
    public string? GovernmentId { get; set; }

    /// <summary>New WhatsApp number in E.164 format (normalized on save), or <see langword="null"/> to leave unchanged. Cannot be changed while the signer has verified WhatsApp on an in-flight (not yet certificated) document.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }
}

/// <summary>Body for <c>PUT /documents/{document_id}/signers/confirm-data</c>.</summary>
public sealed class ConfirmSignerDataRequest
{
    /// <summary>Not sent: confirmation reads only the contact details and terms acceptance. Set the name with <c>Signers.UpdateAsync</c> before creating the assignment.</summary>
    [Obsolete("Not sent by ConfirmDataAsync. Set the name with Signers.UpdateAsync before creating the assignment.")]
    public string? FullName { get; set; }

    /// <summary>Signer's email address to confirm or supply, or <see langword="null"/> to omit.</summary>
    public string? Email { get; set; }

    /// <summary>Not sent: confirmation reads only the contact details and terms acceptance. Set the CPF/CNPJ with <c>Signers.UpdateAsync</c> before creating the assignment.</summary>
    [Obsolete("Not sent by ConfirmDataAsync. Set the CPF/CNPJ with Signers.UpdateAsync before creating the assignment.")]
    public string? GovernmentId { get; set; }

    /// <summary>Required for WhatsApp verification or notification. Saved when absent; otherwise it must match the signer.</summary>
    [JsonPropertyName("whatsapp_phone_number")]
    public string? WhatsAppPhoneNumber { get; set; }

    /// <summary>
    /// Set true to record terms acceptance during data confirmation. Required before a digital-certificate signer opens GET /sign.
    /// </summary>
    public bool? HasAcceptedTerms { get; set; }
}

/// <summary>Legacy verification response model retained for compatibility. The current verification endpoint returns an envelope without data.</summary>
[Obsolete("Use Signers.VerifyAsync. The API returns no data for a verification.")]
public sealed record VerifyEmailResult
{
    /// <summary>Whether the signer's email address is verified.</summary>
    [JsonPropertyName("is_email_verified")]
    public bool IsEmailVerified { get; init; }

    /// <summary>The signer's email address, or <see langword="null"/> when not present.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }
}

/// <summary>Saved language for signing pages and messages in this workspace.</summary>
public sealed record SignerLanguage
{
    /// <summary>Normalized language, pt-BR or en.</summary>
    [JsonPropertyName("language")]
    public required string Language { get; init; }
}
