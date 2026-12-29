using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>A workspace team and its document visibility policy.</summary>
public sealed record Team
{
    /// <summary>Resource discriminator when returned by the API.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Team identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Display name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Who sees a filing besides owners: all team members (team) or only the sender (sender).</summary>
    [JsonPropertyName("visibility")]
    public string Visibility { get; init; } = string.Empty;

    /// <summary>Workspace member identifiers.</summary>
    [JsonPropertyName("member_ids")]
    public IReadOnlyList<string> MemberIds { get; init; } = [];

    /// <summary>Creation time in ISO 8601 format.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>Last change in ISO 8601 format.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>Team creation or partial update. Omitted values keep their defaults or current values.</summary>
public sealed class TeamRequest
{
    /// <summary>Optional case-sensitive Idempotency-Key header, new for each team to create. Repeating a call with the same key returns what the first call created. Updates reject it. The SDK does not retry.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; set; }

    /// <summary>Up to 64 characters. Required on creation.</summary>
    public string? Name { get; set; }

    /// <summary>Either team (default) or sender.</summary>
    public string? Visibility { get; set; }
}

/// <summary>Number of items moved out of a team.</summary>
public sealed record TeamMoveResult
{
    /// <summary>Number of templates moved to the destination.</summary>
    [JsonPropertyName("templates")]
    public int Templates { get; init; }

    /// <summary>Documents moved.</summary>
    [JsonPropertyName("documents")]
    public int Documents { get; init; }

    /// <summary>Envelopes moved.</summary>
    [JsonPropertyName("envelopes")]
    public int Envelopes { get; init; }
}

/// <summary>Result of a team deletion.</summary>
public sealed record DeleteTeamResult
{
    /// <summary>Whether the team was deleted.</summary>
    [JsonPropertyName("deleted")]
    public bool Deleted { get; init; }
}

/// <summary>Membership and credential visibility after adding members.</summary>
public sealed record AddTeamMembersResult
{
    /// <summary>Updated team.</summary>
    [JsonPropertyName("team")]
    public required Team Team { get; init; }

    /// <summary>One entry per added member. Empty for OAuth callers.</summary>
    [JsonPropertyName("credentials")]
    public IReadOnlyList<TeamCredentialReach> Credentials { get; init; } = [];
}

/// <summary>Workspace visibility of a member's API key and integration grants.</summary>
public sealed record TeamCredentialReach
{
    /// <summary>Member ID, present only when adding members.</summary>
    [JsonPropertyName("user_id")]
    public string? UserId { get; init; }

    /// <summary>True when the member's key can see all teams. False also covers an absent key.</summary>
    [JsonPropertyName("api_key")]
    public bool ApiKeyWorkspaceWide { get; init; }

    /// <summary>Active integration grants.</summary>
    [JsonPropertyName("oauth_grants")]
    public IReadOnlyList<TeamGrant> OAuthGrants { get; init; } = [];
}

/// <summary>Visibility granted to an integration in this workspace.</summary>
public sealed record TeamGrant
{
    /// <summary>Grant identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Integration name when available.</summary>
    [JsonPropertyName("client")]
    public string? Client { get; init; }

    /// <summary>True for access to all teams, false for the member's own visibility.</summary>
    [JsonPropertyName("workspace_wide")]
    public bool WorkspaceWide { get; init; }
}

/// <summary>Changes to the visibility of existing credentials. Omitted settings remain unchanged.</summary>
public sealed class UpdateTeamCredentialReachRequest
{
    /// <summary>True grants the member's key access to all teams, false restores member visibility.</summary>
    [JsonPropertyName("api_key")]
    public bool? ApiKeyWorkspaceWide { get; set; }

    /// <summary>Grant IDs mapped to whether they should see all teams.</summary>
    [JsonPropertyName("oauth_grants")]
    public IReadOnlyDictionary<string, bool>? OAuthGrants { get; set; }
}
