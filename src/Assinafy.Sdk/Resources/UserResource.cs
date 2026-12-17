using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>
/// Authenticated-user profile, notification-preference, and cross-account KPI endpoints.
/// </summary>
public sealed class UserResource : BaseResource
{
    internal UserResource(HttpClient http, Action<HttpRequestMessage>? authenticate = null)
        : base(http, authenticate: authenticate) { }

    /// <summary><c>GET /users/self</c> — retrieve the authenticated user's profile. Not available to OAuth access tokens (403); an OAuth application reads the user's identity with <see cref="OAuthResource.GetUserInfoAsync"/>.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The authenticated user's profile.</returns>
    /// <remarks>
    /// Returns the profile and workspace memberships from <c>{ user, accounts }</c>. A direct user object is also accepted.
    /// </remarks>
    public async Task<UserProfile> GetSelfAsync(CancellationToken cancellationToken = default)
    {
        var data = await CallAsync<JsonElement>(
            "users/self",
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        try
        {
            var userData = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("user", out var profile)
                ? profile
                : data;
            if (userData.ValueKind != JsonValueKind.Object)
                throw new JsonException("The user payload is not a JSON object.");

            var user = userData.Deserialize<UserProfile>(JsonOptions);
            if (user is null || string.IsNullOrWhiteSpace(user.Id))
                throw new JsonException("The user payload is missing its required id.");

            return data.TryGetProperty("accounts", out var accounts)
                ? user with { Accounts = accounts.Deserialize<IReadOnlyList<Account>>(JsonOptions) ?? [] }
                : user;
        }
        catch (JsonException ex)
        {
            throw new SerializationException("The API response did not contain a valid authenticated user.", ex);
        }
    }

    /// <summary><c>GET /users/self/notification-preferences</c> — retrieve document, signer, template, and contract email notification preferences. Not available to third-party OAuth applications (403), whatever their scopes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The authenticated user's notification preferences.</returns>
    public Task<NotificationPreferences> GetNotificationPreferencesAsync(
        CancellationToken cancellationToken = default)
    {
        return CallAsync<NotificationPreferences>(
            "users/self/notification-preferences",
            HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /users/self/notification-preferences</c> — merge selected email notification preferences and return the full updated map. Not available to third-party OAuth applications (403), whatever their scopes.</summary>
    /// <param name="request">Preferences to change; null properties are omitted and keep their existing values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The complete updated notification-preference map.</returns>
    public Task<NotificationPreferences> UpdateNotificationPreferencesAsync(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.DocumentCompleted is null &&
            request.SignerDeclined is null &&
            request.DocumentCancelled is null &&
            request.DocumentAboutToExpire is null &&
            request.DocumentExpired is null &&
            request.DocumentExpirationReset is null &&
            request.DocumentProcessingFailed is null &&
            request.TemplateProcessingFailed is null &&
            request.SignerWhatsappFailed is null &&
            request.ContractRenewalNotice is null &&
            request.ContractExpiring is null &&
            request.ContractExpired is null &&
            request.ContractRenewed is null)
            throw new ValidationException("At least one notification preference is required.");

        return CallAsync<NotificationPreferences>(
            "users/self/notification-preferences",
            HttpMethod.Put,
            request,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /users/self/stats</c> — retrieve document KPIs summed across all accounts the authenticated user belongs to. Not available to OAuth access tokens (403); an OAuth application reads its workspace's figures with <see cref="AccountResource.GetStatsAsync"/>.</summary>
    /// <param name="parameters">Optional monthly or daily grouping and target month.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document KPI rows for the requested grouping.</returns>
    public async Task<IReadOnlyList<DocumentStatsRow>> GetStatsAsync(
        DocumentStatsParams? parameters = null,
        CancellationToken cancellationToken = default)
    {
        var path = AppendQueryString("users/self/stats", parameters?.ToQueryParameters());
        return await CallListBodyAsync<DocumentStatsRow>(
            path,
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>GET /users/self/push-preferences</c> — read phone push preferences, separate from email. Unavailable to third-party OAuth applications.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>All push event codes and their enabled flags; new keys may be added.</returns>
    public Task<IReadOnlyDictionary<string, bool>> GetPushPreferencesAsync(CancellationToken cancellationToken = default) =>
        CallAsync<IReadOnlyDictionary<string, bool>>("users/self/push-preferences", HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>PUT /users/self/push-preferences</c> — merge phone push preferences across all workspaces without changing email preferences. Unavailable to third-party OAuth applications.</summary>
    /// <param name="preferences">Nonempty map using exact event names, such as SignerViewed, SignerSigned, DocumentCompleted and SignerIdentityReviewRequired. Omitted keys remain unchanged.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The complete updated push-preference map.</returns>
    public Task<IReadOnlyDictionary<string, bool>> UpdatePushPreferencesAsync(IReadOnlyDictionary<string, bool> preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (preferences.Count == 0) throw new ValidationException("At least one push preference is required.");
        return CallAsync<IReadOnlyDictionary<string, bool>>("users/self/push-preferences", HttpMethod.Put,
            preferences, cancellationToken: cancellationToken);
    }

}
