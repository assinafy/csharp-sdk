using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Workspace teams. Owners manage membership, filing and credential visibility.</summary>
public sealed class TeamResource : BaseResource
{
    internal TeamResource(HttpClient http, string? defaultAccountId, Action<HttpRequestMessage>? authenticate)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>GET /accounts/{accountId}/teams</c> — list teams by name. Requires teams:read for OAuth.</summary>
    public Task<IReadOnlyList<Team>> ListAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallListBodyAsync<Team>($"accounts/{AccountId(accountId)}/teams", HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>POST /accounts/{accountId}/teams</c> — create a named team. Requires Teams, ownership and teams:write for OAuth.</summary>
    public Task<Team> CreateAsync(TeamRequest request, string? accountId = null, CancellationToken cancellationToken = default)
    {
        Validate(request, creating: true);
        return CallAsync<Team>($"accounts/{AccountId(accountId)}/teams", HttpMethod.Post, request, cancellationToken,
            idempotencyKey: request.IdempotencyKey);
    }

    /// <summary><c>PUT /accounts/{accountId}/teams/{teamId}</c> — change the name or visibility. Requires Teams, ownership and teams:write for OAuth.</summary>
    public Task<Team> UpdateAsync(string teamId, TeamRequest request, string? accountId = null, CancellationToken cancellationToken = default)
    {
        Validate(request, creating: false);
        if (request.IdempotencyKey is not null)
            throw new ValidationException("Only team creation accepts an idempotency key.");
        return CallAsync<Team>(TeamPath(teamId, accountId), HttpMethod.Put, request, cancellationToken);
    }

    /// <summary><c>DELETE /accounts/{accountId}/teams/{teamId}</c> — delete an empty team. Returns 409 if it still holds documents, envelopes or templates. Owners only, teams:write for OAuth.</summary>
    public Task<DeleteTeamResult> DeleteAsync(string teamId, string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<DeleteTeamResult>(TeamPath(teamId, accountId), HttpMethod.Delete, cancellationToken: cancellationToken);

    /// <summary><c>DELETE /accounts/{accountId}/teams/{teamId}?team_id=…</c> — move all contents and delete the team in one call. A null destination makes them visible workspace-wide. Owners only, teams:write for OAuth.</summary>
    public Task<DeleteTeamResult> MoveAndDeleteAsync(string teamId, string? destinationTeamId,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        var destination = destinationTeamId is null ? "" : Uri.EscapeDataString(RequireId(destinationTeamId, "Destination team ID"));
        return CallAsync<DeleteTeamResult>($"{TeamPath(teamId, accountId)}?team_id={destination}", HttpMethod.Delete,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /accounts/{accountId}/teams/{teamId}/move</c> — move all documents, envelopes and templates without changing scheduled sends. A null destination makes them visible workspace-wide. Owners only, teams:write for OAuth.</summary>
    public Task<TeamMoveResult> MoveAsync(string teamId, string? destinationTeamId,
        string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<TeamMoveResult>($"{TeamPath(teamId, accountId)}/move", HttpMethod.Put, TeamBody(destinationTeamId), cancellationToken);

    /// <summary><c>POST /accounts/{accountId}/teams/{teamId}/members</c> — add workspace members. Requires Teams, ownership and teams:write for OAuth. OAuth receives no credential details.</summary>
    public Task<AddTeamMembersResult> AddMembersAsync(string teamId, IReadOnlyList<string> userIds,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        if (userIds is not { Count: > 0 } || userIds.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("At least one valid member ID is required.");
        return CallAsync<AddTeamMembersResult>($"{TeamPath(teamId, accountId)}/members", HttpMethod.Post, new { userIds }, cancellationToken);
    }

    /// <summary><c>DELETE /accounts/{accountId}/teams/{teamId}/members/{userId}</c> — remove a member and return the team. Owners only, teams:write for OAuth.</summary>
    public Task<Team> RemoveMemberAsync(string teamId, string userId, string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<Team>($"{TeamPath(teamId, accountId)}/members/{PathSegment(userId, "User ID")}", HttpMethod.Delete,
            cancellationToken: cancellationToken);

    /// <summary><c>GET /accounts/{accountId}/members/{userId}/credentials</c> — read a member's credential visibility. Owners only, unavailable to OAuth apps.</summary>
    public Task<TeamCredentialReach> GetCredentialReachAsync(string userId, string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<TeamCredentialReach>(CredentialsPath(userId, accountId), HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>PUT /accounts/{accountId}/members/{userId}/credentials</c> — update visibility of existing credentials. Widening requires Teams. Owners only, unavailable to OAuth apps.</summary>
    public Task<TeamCredentialReach> UpdateCredentialReachAsync(string userId, UpdateTeamCredentialReachRequest request,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ApiKeyWorkspaceWide is null && request.OAuthGrants is not { Count: > 0 })
            throw new ValidationException("At least one credential setting is required.");
        return CallAsync<TeamCredentialReach>(CredentialsPath(userId, accountId), HttpMethod.Put, request, cancellationToken);
    }

    private string TeamPath(string teamId, string? accountId) =>
        $"accounts/{AccountId(accountId)}/teams/{PathSegment(teamId, "Team ID")}";

    private string CredentialsPath(string userId, string? accountId) =>
        $"accounts/{AccountId(accountId)}/members/{PathSegment(userId, "User ID")}/credentials";

    internal static Dictionary<string, string?> TeamBody(string? teamId) =>
        new() { ["team_id"] = teamId is null ? null : RequireId(teamId, "Team ID") };

    private static void Validate(TeamRequest request, bool creating)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (creating || request.Visibility is null || request.Name is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
            if (request.Name.EnumerateRunes().Count() > 64)
                throw new ValidationException("A team name cannot exceed 64 characters.");
        }
        if (request.Visibility is not (null or "team" or "sender"))
            throw new ValidationException("Team visibility must be team or sender.");
    }
}
