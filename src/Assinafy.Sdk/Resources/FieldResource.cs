using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Field definition management and signer/user field validation endpoints.</summary>
public sealed class FieldResource : BaseResource
{
    internal FieldResource(HttpClient http, string? defaultAccountId = null, Action<HttpRequestMessage>? authenticate = null)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>POST /accounts/{accountId}/fields</c> — create a workspace-scoped field definition.</summary>
    /// <param name="request">Field definition to create (type and name are required).</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created field definition.</returns>
    public Task<FieldDefinition> CreateAsync(
        CreateFieldDefinitionRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Type);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);

        var id = AccountId(accountId);
        return CallAsync<FieldDefinition>(
            $"accounts/{id}/fields",
            HttpMethod.Post,
            request,
            cancellationToken: cancellationToken,
            idempotencyKey: request.IdempotencyKey);
    }

    /// <summary><c>GET /accounts/{accountId}/fields</c> — list field definitions. Use <see cref="FieldListParams"/> to include inactive or standard built-ins.</summary>
    /// <param name="parameters">Optional filters to include inactive or standard built-in fields.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of field definitions and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<FieldDefinition>> ListAsync(
        FieldListParams? parameters = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallListAsync<FieldDefinition>(
            $"accounts/{id}/fields",
            BuildListQuery(parameters),
            cancellationToken);
    }

    /// <summary><c>GET /accounts/{accountId}/fields/{field_id}</c> — fetch a single field definition.</summary>
    /// <param name="fieldId">Field definition to fetch.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested field definition.</returns>
    public Task<FieldDefinition> GetAsync(
        string fieldId,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        var field = PathSegment(fieldId, "Field ID");
        return CallAsync<FieldDefinition>(
            $"accounts/{id}/fields/{field}",
            HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /accounts/{account_id}/fields/{field_id}</c> — update only the supplied settings. Standard fields are fixed. Other predefined fields accept only <c>is_active</c>.</summary>
    /// <param name="fieldId">Field definition to update.</param>
    /// <param name="request">New field-definition values.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated field definition.</returns>
    public Task<FieldDefinition> UpdateAsync(
        string fieldId,
        UpdateFieldDefinitionRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ClearRegex && request.Regex is not null)
            throw new ValidationException("Regex and ClearRegex cannot both be set.");

        var id = AccountId(accountId);
        var field = PathSegment(fieldId, "Field ID");

        return CallAsync<FieldDefinition>(
            $"accounts/{id}/fields/{field}",
            HttpMethod.Put,
            BuildUpdatePayload(request),
            cancellationToken: cancellationToken);
    }

    /// <summary><c>DELETE /accounts/{account_id}/fields/{field_id}</c> — delete a field definition. Will fail if the field has already been used on a document.</summary>
    /// <param name="fieldId">Field definition to delete.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the field definition has been deleted.</returns>
    public Task DeleteAsync(
        string fieldId,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        var field = PathSegment(fieldId, "Field ID");

        return CallVoidAsync(
            $"accounts/{id}/fields/{field}",
            HttpMethod.Delete,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>POST /accounts/{accountId}/fields/{field_id}/validate?signer-access-code={code}</c> — validate a
    /// single value against a field definition on a signer's behalf. Only the access code
    /// authenticates the call; workspace credentials are never sent.
    /// </summary>
    /// <remarks>
    /// Request body: <c>{ "value": … }</c>. Response <c>data</c>: <see cref="FieldValidationResult"/>.
    /// A null or blank access code is rejected rather than falling back to workspace access; use
    /// <see cref="ValidateAsWorkspaceAsync"/> to validate with the client's credentials.
    /// </remarks>
    /// <param name="fieldId">Field definition to validate against.</param>
    /// <param name="request">The value to validate.</param>
    /// <param name="signerAccessCode">Required. The signer's access code.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The validation result for the supplied value.</returns>
    /// <exception cref="ValidationException"><paramref name="signerAccessCode"/> is null or blank.</exception>
    public Task<FieldValidationResult> ValidateAsync(
        string fieldId,
        ValidateFieldValueRequest request,
        string? signerAccessCode = null,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        ValidateCoreAsync(fieldId, request, RequireAccessCode(signerAccessCode), accountId, cancellationToken);

    /// <summary>
    /// <c>POST /accounts/{accountId}/fields/{field_id}/validate</c> — validate a single value against a
    /// field definition with the client's workspace credentials (API key or bearer token).
    /// </summary>
    /// <remarks>Request body: <c>{ "value": … }</c>. Response <c>data</c>: <see cref="FieldValidationResult"/>.</remarks>
    /// <param name="fieldId">Field definition to validate against.</param>
    /// <param name="request">The value to validate.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The validation result for the supplied value.</returns>
    public Task<FieldValidationResult> ValidateAsWorkspaceAsync(
        string fieldId,
        ValidateFieldValueRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        ValidateCoreAsync(fieldId, request, null, accountId, cancellationToken);

    /// <summary>
    /// <c>POST /accounts/{accountId}/fields/validate-multiple?signer-access-code={code}</c> — validate
    /// multiple values at once on a signer's behalf. Only the access code authenticates the call;
    /// workspace credentials are never sent.
    /// </summary>
    /// <remarks>
    /// Request body: <c>[{ "field_id": "…", "value": … }]</c>. Response <c>data</c>: an array of
    /// <see cref="FieldValidationResult"/>. A null or blank access code is rejected rather than falling
    /// back to workspace access; use <see cref="ValidateMultipleAsWorkspaceAsync"/> for that.
    /// </remarks>
    /// <param name="values">Field-value pairs to validate; each references its field definition.</param>
    /// <param name="signerAccessCode">Required. The signer's access code.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One validation result for each submitted field value.</returns>
    /// <exception cref="ValidationException"><paramref name="signerAccessCode"/> is null or blank.</exception>
    public Task<IReadOnlyList<FieldValidationResult>> ValidateMultipleAsync(
        IReadOnlyList<ValidateFieldValueItem> values,
        string? signerAccessCode = null,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        ValidateMultipleCoreAsync(values, RequireAccessCode(signerAccessCode), accountId, cancellationToken);

    /// <summary>
    /// <c>POST /accounts/{accountId}/fields/validate-multiple</c> — validate multiple values at once with
    /// the client's workspace credentials (API key or bearer token).
    /// </summary>
    /// <remarks>Request body: <c>[{ "field_id": "…", "value": … }]</c>. Response <c>data</c>: an array of <see cref="FieldValidationResult"/>.</remarks>
    /// <param name="values">Field-value pairs to validate; each references its field definition.</param>
    /// <param name="accountId">Workspace (account) ID; falls back to the client's configured default when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One validation result for each submitted field value.</returns>
    public Task<IReadOnlyList<FieldValidationResult>> ValidateMultipleAsWorkspaceAsync(
        IReadOnlyList<ValidateFieldValueItem> values,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        ValidateMultipleCoreAsync(values, null, accountId, cancellationToken);

    private Task<FieldValidationResult> ValidateCoreAsync(
        string fieldId,
        ValidateFieldValueRequest request,
        string? accessCode,
        string? accountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = AccountId(accountId);
        var field = PathSegment(fieldId, "Field ID");

        return CallAsync<FieldValidationResult>(
            AppendQueryString($"accounts/{id}/fields/{field}/validate", AccessCodeQueryOrNull(accessCode)),
            HttpMethod.Post,
            request,
            cancellationToken: cancellationToken,
            authenticate: accessCode is null);
    }

    private Task<IReadOnlyList<FieldValidationResult>> ValidateMultipleCoreAsync(
        IReadOnlyList<ValidateFieldValueItem> values,
        string? accessCode,
        string? accountId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        var id = AccountId(accountId);

        return CallListBodyAsync<FieldValidationResult>(
            AppendQueryString($"accounts/{id}/fields/validate-multiple", AccessCodeQueryOrNull(accessCode)),
            HttpMethod.Post,
            values,
            cancellationToken,
            authenticate: accessCode is null);
    }

    /// <summary><c>GET /field-types</c> — list the platform-supported field input types.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supported field types.</returns>
    public async Task<IReadOnlyList<FieldTypeInfo>> ListTypesAsync(
        CancellationToken cancellationToken = default)
    {
        return await CallListBodyAsync<FieldTypeInfo>(
            "field-types",
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static IDictionary<string, string?>? BuildListQuery(FieldListParams? parameters)
    {
        if (parameters is null) return null;

        var query = new Dictionary<string, string?>();
        if (parameters.IncludeInactive.HasValue)
            query["include_inactive"] = parameters.IncludeInactive.Value ? "true" : "false";
        if (parameters.IncludeStandard.HasValue)
            query["include_standard"] = parameters.IncludeStandard.Value ? "true" : "false";

        return query.Count > 0 ? query : null;
    }

    private static Dictionary<string, object?> BuildUpdatePayload(UpdateFieldDefinitionRequest request)
    {
        var body = new Dictionary<string, object?>();
        if (request.Name is not null) body["name"] = request.Name;
        if (request.Type is not null) body["type"] = request.Type;
        if (request.IsRequired.HasValue) body["is_required"] = request.IsRequired.Value;
        if (request.Choices is not null) body["choices"] = request.Choices;
        if (request.Display is not null) body["display"] = request.Display;
        if (request.ClearRegex) body["regex"] = null;
        else if (request.Regex is not null) body["regex"] = request.Regex;
        if (request.IsActive.HasValue) body["is_active"] = request.IsActive.Value;
        return body;
    }

    private static string RequireAccessCode(string? signerAccessCode) =>
        string.IsNullOrWhiteSpace(signerAccessCode)
            ? throw new ValidationException(
                "Signer access code is required. Use ValidateAsWorkspaceAsync or ValidateMultipleAsWorkspaceAsync to validate with the client's credentials.")
            : signerAccessCode;

    private static Dictionary<string, string?>? AccessCodeQueryOrNull(string? accessCode) =>
        accessCode is null ? null : AccessCodeQuery(accessCode);
}
