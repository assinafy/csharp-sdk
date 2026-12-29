using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>
/// The authenticated user's owner-facing email notification preferences. The API returns
/// all preferences; <see langword="true"/> means the corresponding email is enabled.
/// </summary>
public sealed record NotificationPreferences
{
    /// <summary>Email when a signature-request e-mail could not be delivered.</summary>
    [JsonPropertyName("SignerEmailFailed")]
    public bool SignerEmailFailed { get; init; }

    /// <summary>Monthly email when a Free workspace the user owns nears its document limit.</summary>
    [JsonPropertyName("PlanLimitNear")]
    public bool PlanLimitNear { get; init; }

    /// <summary>Monthly email when a Free workspace the user owns uses its last document.</summary>
    [JsonPropertyName("PlanLimitReached")]
    public bool PlanLimitReached { get; init; }

    /// <summary>Email when every signer has signed and the document is certified.</summary>
    [JsonPropertyName("DocumentCompleted")]
    public bool DocumentCompleted { get; init; }

    /// <summary>Email when a signer declines to sign.</summary>
    [JsonPropertyName("SignerDeclined")]
    public bool SignerDeclined { get; init; }

    /// <summary>Email when a document is cancelled.</summary>
    [JsonPropertyName("DocumentCancelled")]
    public bool DocumentCancelled { get; init; }

    /// <summary>Email when a signature deadline is approaching.</summary>
    [JsonPropertyName("DocumentAboutToExpire")]
    public bool DocumentAboutToExpire { get; init; }

    /// <summary>Email when a signature deadline passes.</summary>
    [JsonPropertyName("DocumentExpired")]
    public bool DocumentExpired { get; init; }

    /// <summary>Email when a signature deadline is extended.</summary>
    [JsonPropertyName("DocumentExpirationReset")]
    public bool DocumentExpirationReset { get; init; }

    /// <summary>Email when an uploaded document cannot be processed.</summary>
    [JsonPropertyName("DocumentProcessingFailed")]
    public bool DocumentProcessingFailed { get; init; }

    /// <summary>Email when a template cannot be processed.</summary>
    [JsonPropertyName("TemplateProcessingFailed")]
    public bool TemplateProcessingFailed { get; init; }

    /// <summary>Email when a WhatsApp notification to a signer cannot be delivered.</summary>
    [JsonPropertyName("SignerWhatsappFailed")]
    public bool SignerWhatsappFailed { get; init; }

    /// <summary>Email when a tracked contract enters its notice period before ending or renewing.</summary>
    [JsonPropertyName("ContractRenewalNotice")]
    public bool ContractRenewalNotice { get; init; }

    /// <summary>Email when a tracked contract ends in 45 or 30 days.</summary>
    [JsonPropertyName("ContractExpiring")]
    public bool ContractExpiring { get; init; }

    /// <summary>Email when a tracked contract ends without renewal.</summary>
    [JsonPropertyName("ContractExpired")]
    public bool ContractExpired { get; init; }

    /// <summary>Email when a tracked contract automatically renews into its next term.</summary>
    [JsonPropertyName("ContractRenewed")]
    public bool ContractRenewed { get; init; }
}

/// <summary>
/// Body for <c>PUT /users/self/notification-preferences</c>. Only non-null properties are
/// sent, so omitted preferences retain their existing values.
/// </summary>
public sealed class UpdateNotificationPreferencesRequest
{
    /// <summary>Email when a signature-request e-mail could not be delivered, or <see langword="null"/> to leave unchanged.</summary>
    [JsonPropertyName("SignerEmailFailed")]
    public bool? SignerEmailFailed { get; set; }

    /// <summary>Monthly email when a Free workspace the user owns nears its document limit.</summary>
    [JsonPropertyName("PlanLimitNear")]
    public bool? PlanLimitNear { get; set; }

    /// <summary>Monthly email when a Free workspace the user owns uses its last document.</summary>
    [JsonPropertyName("PlanLimitReached")]
    public bool? PlanLimitReached { get; set; }

    /// <summary>Enable or disable the document-completed email.</summary>
    [JsonPropertyName("DocumentCompleted")]
    public bool? DocumentCompleted { get; set; }

    /// <summary>Enable or disable the signer-declined email.</summary>
    [JsonPropertyName("SignerDeclined")]
    public bool? SignerDeclined { get; set; }

    /// <summary>Enable or disable the document-cancelled email.</summary>
    [JsonPropertyName("DocumentCancelled")]
    public bool? DocumentCancelled { get; set; }

    /// <summary>Enable or disable the document-about-to-expire email.</summary>
    [JsonPropertyName("DocumentAboutToExpire")]
    public bool? DocumentAboutToExpire { get; set; }

    /// <summary>Enable or disable the document-expired email.</summary>
    [JsonPropertyName("DocumentExpired")]
    public bool? DocumentExpired { get; set; }

    /// <summary>Enable or disable the document-expiration-reset email.</summary>
    [JsonPropertyName("DocumentExpirationReset")]
    public bool? DocumentExpirationReset { get; set; }

    /// <summary>Enable or disable the document-processing-failed email.</summary>
    [JsonPropertyName("DocumentProcessingFailed")]
    public bool? DocumentProcessingFailed { get; set; }

    /// <summary>Enable or disable the template-processing-failed email.</summary>
    [JsonPropertyName("TemplateProcessingFailed")]
    public bool? TemplateProcessingFailed { get; set; }

    /// <summary>Enable or disable the signer-WhatsApp-failed email.</summary>
    [JsonPropertyName("SignerWhatsappFailed")]
    public bool? SignerWhatsappFailed { get; set; }

    /// <summary>Enable or disable the contract-renewal-notice email.</summary>
    [JsonPropertyName("ContractRenewalNotice")]
    public bool? ContractRenewalNotice { get; set; }

    /// <summary>Enable or disable the contract-expiring email.</summary>
    [JsonPropertyName("ContractExpiring")]
    public bool? ContractExpiring { get; set; }

    /// <summary>Enable or disable the contract-expired email.</summary>
    [JsonPropertyName("ContractExpired")]
    public bool? ContractExpired { get; set; }

    /// <summary>Enable or disable the contract-renewed email.</summary>
    [JsonPropertyName("ContractRenewed")]
    public bool? ContractRenewed { get; set; }
}

/// <summary>The authenticated user returned by <c>GET /users/self</c>.</summary>
public sealed record UserProfile
{
    /// <summary>Workspace memberships returned alongside the user, empty for a profile-only response.</summary>
    [JsonPropertyName("accounts")]
    public IReadOnlyList<Account> Accounts { get; init; } = [];

    /// <summary>Preferred message language, or null until chosen.</summary>
    [JsonPropertyName("language")]
    public string? Language { get; init; }

    /// <summary>Unique user identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>User's full name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>User's email address.</summary>
    [JsonPropertyName("email")]
    public string Email { get; init; } = string.Empty;

    /// <summary>User's telephone number, or <see langword="null"/> when not set.</summary>
    [JsonPropertyName("telephone")]
    public string? Telephone { get; init; }

    /// <summary>User's government ID (e.g. CPF/CNPJ), or <see langword="null"/> when not set.</summary>
    [JsonPropertyName("government_id")]
    public string? GovernmentId { get; init; }

    /// <summary>Whether the user's email address has been verified.</summary>
    [JsonPropertyName("is_email_verified")]
    public bool IsEmailVerified { get; init; }

    /// <summary>Whether the user has accepted the terms of use.</summary>
    [JsonPropertyName("has_accepted_terms")]
    public bool HasAcceptedTerms { get; init; }

    /// <summary>Whether multi-factor authentication is enabled, when reported.</summary>
    [JsonPropertyName("is_mfa_enabled")]
    public bool? IsMfaEnabled { get; init; }

    /// <summary>Whether the user has a password set, or <see langword="null"/> when the endpoint does not report it.</summary>
    [JsonPropertyName("is_password_set")]
    public bool? IsPasswordSet { get; init; }

    /// <summary>User creation timestamp (ISO-8601 date-time).</summary>
    [JsonPropertyName("created_at")]
    public string CreatedAt { get; init; } = string.Empty;

    /// <summary>Scheduled account-deletion timestamp (ISO-8601 date-time), or <see langword="null"/> when deletion is not scheduled.</summary>
    [JsonPropertyName("to_be_deleted_at")]
    public string? ToBeDeletedAt { get; init; }
}
