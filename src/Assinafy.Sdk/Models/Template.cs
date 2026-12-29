using System.Text.Json;
using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>
/// Changes to apply to a reusable template. Omitted properties leave their current values unchanged.
/// </summary>
public sealed class UpdateTemplateRequest
{
    /// <summary>The template's new display name, or <see langword="null"/> to leave it unchanged.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>The uploaded file name shown on the template, or <see langword="null"/> to leave it unchanged. This does not name documents created from the template.</summary>
    [JsonPropertyName("document_name")]
    public string? DocumentName { get; init; }

    /// <summary>The new default invitation message, or <see langword="null"/> to leave it unchanged.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }
}

/// <summary>A signer or editor role defined by a template. Supply one signer per role when creating a document from the template.</summary>
public sealed record TemplateRole
{
    /// <summary>Resource type discriminator, present when a role is created or updated.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>The role's unique identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable role name (e.g. <c>Editor</c>).</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The role's assignment type: <c>Editor</c>, <c>Signer</c> or <c>CopyReceiver</c>, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("assignment_type")]
    public string? AssignmentType { get; init; }

    /// <summary>ISO-8601 date-time when the role was created, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>ISO-8601 date-time when the role was last updated, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>A field placed on a template page and bound to a role.</summary>
public sealed record TemplateFieldPlacement
{
    /// <summary>The placement's unique identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Identifier of the underlying field; matches the <c>field_id</c> used when creating a document from the template.</summary>
    [JsonPropertyName("field_id")]
    public string FieldId { get; init; } = string.Empty;

    /// <summary>Identifier of the <see cref="TemplateRole"/> this field is assigned to.</summary>
    [JsonPropertyName("role_id")]
    public string RoleId { get; init; } = string.Empty;

    /// <summary>Optional display label for the field.</summary>
    [JsonPropertyName("label")]
    public string? Label { get; init; }

    /// <summary>Rendering metadata for the placement, as raw JSON.</summary>
    [JsonPropertyName("display_settings")]
    public JsonElement? DisplaySettings { get; init; }

    /// <summary>ISO-8601 date-time when the placement was created, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>ISO-8601 date-time when the placement was last updated, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>A single page of a template, with its geometry and the fields placed on it.</summary>
public sealed record TemplatePage : PageBase
{
    /// <summary>The field placements positioned on this page.</summary>
    [JsonPropertyName("fields")]
    public IReadOnlyList<TemplateFieldPlacement> Fields { get; init; } = [];
}

/// <summary>
/// A template as returned by the list-templates endpoint
/// (<c>GET /accounts/{account_id}/templates</c>).
/// </summary>
public record TemplateListItem
{
    /// <summary>Tags automatically applied to documents created from this template. Lists leave it empty unless requested with <c>expand=default_document_tags</c>.</summary>
    [JsonPropertyName("default_document_tags")]
    public IReadOnlyList<Tag> DefaultDocumentTags { get; init; } = [];

    /// <summary>Filing team, inherited by future documents. Every team member sees the template. Null for workspace-wide templates.</summary>
    [JsonPropertyName("team_id")]
    public string? TeamId { get; init; }

    /// <summary>Resource type discriminator; <c>template</c> for templates.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>The template's unique identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>The template name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The uploaded file name shown on the template, or <see langword="null"/> when unset. Documents created from the template use their requested name or the template's <see cref="Name"/>.</summary>
    [JsonPropertyName("document_name")]
    public string? DocumentName { get; init; }

    /// <summary>Default invitation message sent to signers, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>Processing status: New, Uploading, Uploaded, Processing, Ready or Failed.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>The template's pages, each with its field placements.</summary>
    [JsonPropertyName("pages")]
    public IReadOnlyList<TemplatePage> Pages { get; init; } = [];

    /// <summary>The roles defined by the template; supply one signer per role when creating a document.</summary>
    [JsonPropertyName("roles")]
    public IReadOnlyList<TemplateRole> Roles { get; init; } = [];

    /// <summary>Tags attached to the template itself.</summary>
    [JsonPropertyName("tags")]
    public IReadOnlyList<Tag> Tags { get; init; } = [];

    /// <summary>ISO-8601 date-time when the template was created.</summary>
    [JsonPropertyName("created_at")]
    public string CreatedAt { get; init; } = string.Empty;

    /// <summary>ISO-8601 date-time when the template was last updated, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>
/// Full template payload returned by the single-template endpoint (<c>GET
/// /accounts/{account_id}/templates/{template_id}</c>). It always carries
/// <see cref="TemplateListItem.DefaultDocumentTags"/>.
/// </summary>
public sealed record TemplateDetails : TemplateListItem;
