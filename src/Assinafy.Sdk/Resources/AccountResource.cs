using Assinafy.Sdk.Models;
using Assinafy.Sdk.Exceptions;

namespace Assinafy.Sdk.Resources;

/// <summary>
/// Workspace account management: list the caller's accounts, create/read/update/delete
/// an account, read its branding theme and document KPIs, and manage its logo image. The account-scoped
/// methods fall back to the client's default account ID when none is passed.
/// </summary>
public sealed class AccountResource : BaseResource
{
    internal AccountResource(HttpClient http, string? defaultAccountId = null, Action<HttpRequestMessage>? authenticate = null)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>GET /accounts/{accountId}/document-retention</c> — read the owner's retention setting on an eligible plan.</summary>
    /// <param name="accountId">Workspace ID. Defaults to the configured workspace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Workspace retention period, or null in Period when disabled.</returns>
    public Task<DocumentRetentionSetting> GetDocumentRetentionAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentRetentionSetting>($"accounts/{AccountId(accountId)}/document-retention", HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>PUT /accounts/{accountId}/document-retention</c> — set the period for all finished documents, including existing ones.</summary>
    /// <remarks>Owners only. Null stops future hiding but does not restore hidden documents. Restore those separately before erasure.</remarks>
    /// <param name="period">P3M, P6M, P12M, P24M, P60M or explicit null to stop new hidings.</param>
    /// <param name="accountId">Workspace ID. Defaults to the configured workspace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The saved workspace period.</returns>
    public Task<DocumentRetentionSetting> SetDocumentRetentionAsync(string? period, string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        if (period is not (null or "P3M" or "P6M" or "P12M" or "P24M" or "P60M"))
            throw new ValidationException("Retention must be P3M, P6M, P12M, P24M, P60M or null.");
        return CallAsync<DocumentRetentionSetting>($"accounts/{AccountId(accountId)}/document-retention", HttpMethod.Put,
            new Dictionary<string, string?> { ["period"] = period }, cancellationToken);
    }

    /// <summary><c>GET /accounts/{accountId}/document-retention/hidden</c> — list restorable documents, newest hiding first. Owners on any plan can page through up to 100 per page.</summary>
    /// <param name="page">One-based page number.</param>
    /// <param name="perPage">Page size, default 20 and maximum 100.</param>
    /// <param name="accountId">Workspace ID. Defaults to the configured workspace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Hidden documents with their scheduled erasure dates and pagination metadata.</returns>
    public Task<PaginatedResult<HiddenDocument>> ListHiddenDocumentsAsync(int? page = null, int? perPage = null,
        string? accountId = null, CancellationToken cancellationToken = default) =>
        CallListAsync<HiddenDocument>($"accounts/{AccountId(accountId)}/document-retention/hidden",
            new Dictionary<string, string?> { ["page"] = page?.ToString(), ["per-page"] = perPage?.ToString() }, cancellationToken);

    /// <summary><c>PUT /accounts/{accountId}/document-retention/hidden/{documentId}/restore</c> — restore and keep a retention-hidden document in its team. Owners only. Erasure already started returns 410.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="accountId">Workspace ID. Defaults to the configured workspace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Retention status after the restore request.</returns>
    public Task<DocumentRetention> RestoreHiddenDocumentAsync(string documentId, string? accountId = null,
        CancellationToken cancellationToken = default) =>
        CallAsync<DocumentRetention>($"accounts/{AccountId(accountId)}/document-retention/hidden/{PathSegment(documentId, "Document ID")}/restore",
            HttpMethod.Put, cancellationToken: cancellationToken);

    /// <summary><c>GET /accounts</c> — list the workspace accounts the authenticated user belongs to.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The accounts available to the authenticated user.</returns>
    public async Task<IReadOnlyList<Account>> ListAsync(CancellationToken cancellationToken = default)
    {
        return await CallListBodyAsync<Account>(
            "accounts",
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>POST /accounts</c> — create a new workspace account owned by the authenticated user.</summary>
    /// <remarks>Additional workspaces require ownership of a workspace with an active paid subscription or an active user contract; otherwise the API answers 403 <c>FreeWorkspaceLimit</c>.</remarks>
    /// <param name="request">New account details; <c>Name</c> is required.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created account.</returns>
    public Task<Account> CreateAsync(
        CreateAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);

        return CallAsync<Account>(
            "accounts",
            HttpMethod.Post,
            request,
            cancellationToken: cancellationToken,
            idempotencyKey: request.IdempotencyKey);
    }

    /// <summary><c>GET /accounts/{account_id}</c> — retrieve a workspace account the user belongs to.</summary>
    /// <param name="accountId">Account to retrieve; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested account.</returns>
    public Task<Account> GetAsync(
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallAsync<Account>(
            $"accounts/{id}",
            HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /accounts/{account_id}</c> — update a workspace account's profile. Only non-null request properties are sent.</summary>
    /// <param name="request">Fields to update; only non-null properties are sent, leaving the rest unchanged.</param>
    /// <param name="accountId">Account to update; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated account.</returns>
    public Task<Account> UpdateAsync(
        UpdateAccountRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ClearPrimaryColor && request.PrimaryColor is not null ||
            request.ClearSecondaryColor && request.SecondaryColor is not null)
            throw new ValidationException("A brand color cannot be both set and cleared.");

        var id = AccountId(accountId);
        var body = new Dictionary<string, object?>();
        if (request.Name is not null) body["name"] = request.Name;
        if (request.PrimaryColor is not null || request.ClearPrimaryColor) body["primary_color"] = request.PrimaryColor;
        if (request.SecondaryColor is not null || request.ClearSecondaryColor) body["secondary_color"] = request.SecondaryColor;
        if (request.NotificationSenderType is not null) body["notification_sender_type"] = request.NotificationSenderType;
        if (request.RequireMfa is not null) body["require_mfa"] = request.RequireMfa;

        return CallAsync<Account>(
            $"accounts/{id}",
            HttpMethod.Put,
            body,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>DELETE /accounts/{account_id}</c> — delete a workspace account. When <paramref name="force"/>
    /// is <see langword="false"/> (default) the API returns <c>400</c> with a <c>restrictions</c> list
    /// if the workspace has an active paid subscription; pass <see langword="true"/> to cancel any
    /// active subscription automatically and delete immediately.
    /// </summary>
    /// <remarks>
    /// Each <c>restrictions</c> entry names a blocker by code: <c>ActivePaidSubscription</c>, and
    /// <c>PendingDocuments</c>, which only appears together with it. The list is preserved on
    /// <see cref="Exceptions.ApiException.Details"/>. An OAuth application token, a deactivated
    /// membership or a role without permission answers 403.
    /// </remarks>
    /// <param name="force">When <see langword="true"/>, cancels any active paid subscription and deletes immediately; when <see langword="false"/> (default) the delete is refused with <c>400</c> if a paid subscription is active.</param>
    /// <param name="accountId">Account to delete; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the account has been deleted.</returns>
    public Task DeleteAsync(
        bool force = false,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallVoidAsync(
            $"accounts/{id}",
            HttpMethod.Delete,
            force ? new Dictionary<string, object?> { ["force"] = true } : null,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /accounts/{account_id}/theme</c> — retrieve the account's branding theme (name, colors, and logo URL).</summary>
    /// <param name="accountId">Account whose theme to retrieve; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account's public branding theme.</returns>
    public Task<AccountTheme> GetThemeAsync(
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallAsync<AccountTheme>(
            $"accounts/{id}/theme",
            HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /accounts/{account_id}/stats</c> — retrieve the account's document KPI series.</summary>
    /// <param name="parameters">Optional monthly or daily grouping and target month.</param>
    /// <param name="accountId">Account whose KPIs to retrieve; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document KPI rows for the requested periods.</returns>
    public async Task<IReadOnlyList<DocumentStatsRow>> GetStatsAsync(
        DocumentStatsParams? parameters = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        var path = AppendQueryString($"accounts/{id}/stats", parameters?.ToQueryParameters());
        return await CallListBodyAsync<DocumentStatsRow>(
            path,
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>GET /accounts/{account_id}/logo</c> — download the account logo image binary. Throws <c>404</c> when no logo is set.</summary>
    /// <param name="accountId">Account whose logo to download; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw logo image bytes.</returns>
    public Task<byte[]> DownloadLogoAsync(
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallBinaryAsync($"accounts/{id}/logo", HttpMethod.Get, cancellationToken);
    }

    /// <summary><c>POST /accounts/{account_id}/logo</c> — upload or replace the account logo image (multipart <c>file</c> field).</summary>
    /// <param name="imageStream">The logo image content to upload.</param>
    /// <param name="fileName">File name for the uploaded logo.</param>
    /// <param name="contentType">MIME type of the image (default <c>image/png</c>).</param>
    /// <param name="accountId">Account whose logo to set; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the logo has been uploaded.</returns>
    public Task UploadLogoAsync(
        Stream imageStream,
        string fileName,
        string contentType = "image/png",
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        CallContentVoidAsync($"accounts/{AccountId(accountId)}/logo", HttpMethod.Post,
            LogoContent(imageStream, fileName, contentType), cancellationToken);

    /// <summary><c>POST /accounts/{accountId}/logo</c> — upload a multipart file and return its media type, version and update time. The stream remains open.</summary>
    public Task<AccountLogo> UploadLogoWithResultAsync(Stream imageStream, string fileName,
        string contentType = "image/png", string? accountId = null, CancellationToken cancellationToken = default) =>
        CallContentAsync<AccountLogo>($"accounts/{AccountId(accountId)}/logo", HttpMethod.Post,
            LogoContent(imageStream, fileName, contentType), cancellationToken);

    private static MultipartFormDataContent LogoContent(Stream imageStream, string fileName, string contentType)
    {
        ArgumentNullException.ThrowIfNull(imageStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return BuildUploadContent(imageStream, fileName, ParseContentType(contentType).ToString());
    }

    /// <summary><c>DELETE /accounts/{account_id}/logo</c> — remove the account logo image.</summary>
    /// <param name="accountId">Account whose logo to remove; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the logo has been removed.</returns>
    public Task DeleteLogoAsync(
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallVoidAsync($"accounts/{id}/logo", HttpMethod.Delete, cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /accounts/{accountId}?expand=signing_features</c> — read the workspace and the signing features its plan allows.</summary>
    /// <param name="accountId">Workspace; falls back to the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account with its signing_features map.</returns>
    public Task<Account> GetWithSigningFeaturesAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<Account>($"accounts/{AccountId(accountId)}?expand=signing_features", HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>GET /accounts/{accountId}/customer</c> — read the workspace identity. Owners only, unavailable to OAuth apps. Unsaved fields are null.</summary>
    public Task<AccountIdentity> GetIdentityAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<AccountIdentity>($"accounts/{AccountId(accountId)}/customer", HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>PUT /accounts/{accountId}/customer</c> — save the full identity initially or update selected fields. Owners only, unavailable to OAuth apps.</summary>
    public Task<AccountIdentity> UpdateIdentityAsync(UpdateAccountIdentityRequest request,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CallAsync<AccountIdentity>($"accounts/{AccountId(accountId)}/customer", HttpMethod.Put, request, cancellationToken);
    }

    /// <summary><c>GET /accounts/{accountId}/usage</c> — read plan and allowance balances, without prices or payments. Third-party OAuth applications receive 403.</summary>
    /// <param name="accountId">Workspace; falls back to the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The subscription type, included features, plan name, next document renewal date and balances.</returns>
    public Task<AccountUsage> GetUsageAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<AccountUsage>($"accounts/{AccountId(accountId)}/usage", HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>GET /accounts/{accountId}/notification-policy</c> — read workspace notification rules and whether the user can edit them. Unavailable to third-party OAuth applications.</summary>
    /// <param name="accountId">Workspace; falls back to the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The complete policy.</returns>
    public Task<NotificationPolicy> GetNotificationPolicyAsync(string? accountId = null, CancellationToken cancellationToken = default) =>
        CallAsync<NotificationPolicy>($"accounts/{AccountId(accountId)}/notification-policy", HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>PUT /accounts/{accountId}/notification-policy</c> — merge selected workspace notification rules. Owners only; third-party OAuth applications receive 403.</summary>
    /// <remarks>A disabled event reaches nobody, regardless of individual preferences. Identity review email is always sent; its event switch controls push only.</remarks>
    /// <param name="request">Event keys to change and/or owners_receive_all. Omitted fields remain unchanged.</param>
    /// <param name="accountId">Workspace; falls back to the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The full updated policy.</returns>
    public Task<NotificationPolicy> UpdateNotificationPolicyAsync(UpdateNotificationPolicyRequest request,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Events is not { Count: > 0 } && request.OwnersReceiveAll is null)
            throw new ValidationException("At least one notification-policy setting is required.");
        return CallAsync<NotificationPolicy>($"accounts/{AccountId(accountId)}/notification-policy", HttpMethod.Put,
            request, cancellationToken: cancellationToken);
    }

}
