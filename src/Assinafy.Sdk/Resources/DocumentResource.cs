using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Documents resource: upload, list, get, download, verify, and activities.</summary>
public sealed class DocumentResource : BaseResource
{
    private static readonly IReadOnlySet<string> ReadyStatuses = new HashSet<string>
    {
        "metadata_ready", "pending_signature", "pending_identity_review", "certificating", "certificated",
    };

    private static readonly IReadOnlySet<string> FailedStatuses = new HashSet<string>
    {
        "failed", "rejected_by_signer", "rejected_by_user", "expired",
    };

    internal DocumentResource(HttpClient http, string? defaultAccountId = null, Action<HttpRequestMessage>? authenticate = null)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>GET /documents/{documentId}/retention</c> — read the announced hiding date and keep decision. Requires an owner on an eligible plan.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The announced hiding date and whether the document is kept.</returns>
    public Task<DocumentRetention> GetRetentionAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentRetention>($"documents/{PathSegment(documentId, "Document ID")}/retention",
            HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>PUT /documents/{documentId}/retention/keep</c> — exempt this document from retention and cancel any announced hiding. Owners only and idempotent.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Retention status with Kept set to true.</returns>
    public Task<DocumentRetention> KeepAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentRetention>($"documents/{PathSegment(documentId, "Document ID")}/retention/keep",
            HttpMethod.Put, cancellationToken: cancellationToken);

    /// <summary><c>GET /documents/statuses</c> — list all possible document status codes and whether each is deletable.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The supported document statuses and their deletion rules.</returns>
    public Task<IReadOnlyList<DocumentStatusInfo>> ListStatusesAsync(
        CancellationToken cancellationToken = default)
    {
        return CallListBodyAsync<DocumentStatusInfo>(
            "documents/statuses",
            HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>POST /accounts/{account_id}/documents</c> — upload a PDF, DOC, DOCX or ODT to a workspace. Office documents are converted to PDF.
    /// This method validates the file extension and, for seekable streams, the 25MB cap against
    /// the bytes remaining from the current position. The API enforces size for every stream and
    /// additionally enforces a 2000-page limit server-side.
    /// </summary>
    /// <param name="fileStream">The file content to upload.</param>
    /// <param name="fileName">File name ending in .pdf, .doc, .docx or .odt (case-insensitive).</param>
    /// <param name="accountId">Workspace account to upload into; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The uploaded document and its initial processing state.</returns>
    public Task<DocumentDetails> UploadAsync(
        Stream fileStream,
        string fileName,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        UploadCoreAsync(fileStream, fileName, null, null, accountId, cancellationToken);

    /// <summary><c>POST /accounts/{accountId}/documents</c> — upload a PDF or Office document directly into a team. Requires Teams and membership or ownership. The stream stays open.</summary>
    public Task<DocumentDetails> UploadToTeamAsync(Stream fileStream, string fileName, string teamId,
        string? accountId = null, CancellationToken cancellationToken = default) =>
        UploadCoreAsync(fileStream, fileName, RequireId(teamId, "Team ID"), null, accountId, cancellationToken);

    /// <summary><c>POST /accounts/{accountId}/documents</c> — upload with a team or an idempotency key. The stream stays open and must be rewound before repeating the call.</summary>
    /// <param name="fileStream">Readable PDF, DOC, DOCX or ODT stream.</param>
    /// <param name="fileName">File name with its extension.</param>
    /// <param name="options">Team and per-request idempotency key.</param>
    /// <param name="accountId">Workspace account context; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The uploaded document, or the first one when the key is repeated.</returns>
    public Task<DocumentDetails> UploadWithOptionsAsync(Stream fileStream, string fileName, UploadDocumentOptions options,
        string? accountId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return UploadCoreAsync(fileStream, fileName, options.TeamId is null ? null : RequireId(options.TeamId, "Team ID"),
            options.IdempotencyKey, accountId, cancellationToken);
    }

    /// <summary><c>PUT /documents/{documentId}/team</c> — file a document under a team. Only owners may pass null to make it visible workspace-wide. Move envelope documents through their envelope.</summary>
    public Task<DocumentDetails> SetTeamAsync(string documentId, string? teamId, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentDetails>($"documents/{PathSegment(documentId, "Document ID")}/team", HttpMethod.Put,
            TeamResource.TeamBody(teamId), cancellationToken);

    internal async Task<DocumentDetails> UploadCoreAsync(Stream fileStream, string fileName, string? teamId,
        string? idempotencyKey, string? accountId, CancellationToken cancellationToken)
    {
        var contentType = ValidateUpload(fileStream, fileName, "Document", allowOffice: true);

        var id = AccountId(accountId);

        using var content = BuildUploadContent(fileStream, fileName, contentType);
        if (teamId is not null) content.Add(new StringContent(teamId), "team_id");

        var result = await CallContentAsync<DocumentDetails>(
            $"accounts/{id}/documents",
            HttpMethod.Post,
            content,
            cancellationToken: cancellationToken,
            idempotencyKey: idempotencyKey).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(result.Id))
            throw new SerializationException("Upload succeeded but no document ID was returned.");

        return result;
    }

    /// <summary><c>GET /accounts/{account_id}/documents</c> — list documents in the workspace with optional filters (<c>status</c>, <c>method</c>, <c>search</c>, <c>sort</c>, <c>page</c>, <c>per-page</c>).</summary>
    /// <param name="queryParams">
    /// Optional filters. Accepted keys: <c>status</c> (a document status code, e.g. <c>pending_signature</c>);
    /// <c>method</c> (<c>virtual</c> or <c>collect</c>, see <see cref="AssignmentMethods"/>);
    /// <c>search</c> (partial match on document name or a signer's name/email); <c>tags</c> (comma-separated tag IDs,
    /// returning documents that carry all of them); <c>envelope_id</c> (one envelope); <c>sort</c> (<c>name</c> or <c>updated_at</c>);
    /// <c>page</c> (1-based page number); and <c>per-page</c> (page size).
    /// </param>
    /// <param name="accountId">Workspace account whose documents to list; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of documents and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<DocumentListItem>> ListAsync(
        IDictionary<string, string?>? queryParams = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallListAsync<DocumentListItem>($"accounts/{id}/documents", queryParams, cancellationToken);
    }

    /// <summary><c>GET /documents/{document_id}</c> — fetch full document details including assignment and artifacts.</summary>
    /// <param name="documentId">Document to fetch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested document details.</returns>
    public Task<DocumentDetails> GetAsync(string documentId, CancellationToken cancellationToken = default)
    {
        var id = PathSegment(documentId, "Document ID");
        return CallAsync<DocumentDetails>($"documents/{id}", HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>DELETE /documents/{documentId}</c> — delete a document in a deletable status (see <see cref="ListStatusesAsync"/>).
    /// A <c>pending_signature</c> or <c>pending_identity_review</c> document is cancelled first, exactly as
    /// <see cref="CancelAsync"/> does, and its signers and owner are told. A document of an envelope cannot be
    /// deleted while any envelope document is open; cancel the envelope first.
    /// </summary>
    /// <param name="documentId">Document to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the document has been deleted.</returns>
    public Task DeleteAsync(string documentId, CancellationToken cancellationToken = default)
    {
        var id = PathSegment(documentId, "Document ID");
        return CallVoidAsync($"documents/{id}", HttpMethod.Delete,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>DELETE /documents/{documentId}?unassigned_only=true</c> — atomically delete a document only
    /// when it has no assignment. An assigned document is preserved and returns 409
    /// <c>DocumentAssigned</c> instead of being cancelled.
    /// </summary>
    /// <param name="documentId">Document to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the document has been deleted.</returns>
    public Task DeleteIfUnassignedAsync(
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var id = PathSegment(documentId, "Document ID");
        var path = AppendQueryString($"documents/{id}", new Dictionary<string, string?>
        {
            ["unassigned_only"] = "true",
        });
        return CallVoidAsync(path, HttpMethod.Delete,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>PUT /documents/{documentId}/cancel</c> — cancel a <c>pending_signature</c> or
    /// <c>pending_identity_review</c> document and keep it. It moves to <c>rejected_by_user</c>; signers and the
    /// owner are told, and the document, files and history stay. A document not out for signature answers 400; a
    /// document every signer signed answers 409 <c>DocumentClosed</c>; a document of an open envelope answers 409
    /// <c>EnvelopeOpen</c> (cancel the envelope or remove the document from it instead). Requires documents:write.
    /// </summary>
    /// <param name="documentId">Document to cancel.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The cancelled document.</returns>
    public Task<DocumentDetails> CancelAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentDetails>($"documents/{PathSegment(documentId, "Document ID")}/cancel", HttpMethod.Put,
            cancellationToken: cancellationToken);

    /// <summary>
    /// <c>PATCH /documents/{document_id}</c> — rename a document. Only permitted before any assignment
    /// exists (status <c>uploaded</c> or <c>metadata_ready</c> with no signers); once signing has started
    /// or the document is certificated the name is locked. The server normalizes the name (diacritics are
    /// removed and unsupported characters are replaced with dashes), so the returned name may differ.
    /// </summary>
    /// <param name="documentId">Document to rename.</param>
    /// <param name="name">The new document name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document with its normalized, updated name.</returns>
    public Task<DocumentDetails> RenameAsync(
        string documentId,
        string name,
        CancellationToken cancellationToken = default)
    {
        var id = PathSegment(documentId, "Document ID");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return CallAsync<DocumentDetails>(
            $"documents/{id}",
            HttpMethod.Patch,
            new Dictionary<string, object?> { ["name"] = name },
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// <c>GET /accounts/{account_id}/documents/search</c> — search documents by name, returning a compact
    /// representation (without the expanded <c>assignment</c> and <c>pages</c> that <see cref="ListAsync"/>
    /// includes). Use <see cref="ListAsync"/> when you need the full document shape.
    /// </summary>
    /// <param name="search">Case-insensitive search term matched against document names.</param>
    /// <param name="status">Optional document status filter.</param>
    /// <param name="page">Optional 1-based page number.</param>
    /// <param name="perPage">Optional page size.</param>
    /// <param name="accountId">Workspace account; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of matching documents and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<DocumentListItem>> SearchAsync(
        string? search = null,
        string? status = null,
        int? page = null,
        int? perPage = null,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        SearchAsync(search, status, page, perPage, accountId, null, cancellationToken);

    /// <summary><c>GET /accounts/{account_id}/documents/search</c> — search documents by name with an explicit sort order, returning compact document records.</summary>
    /// <param name="search">Case-insensitive search term matched against document names, or null for all documents.</param>
    /// <param name="status">Optional document status filter.</param>
    /// <param name="page">Optional 1-based page number.</param>
    /// <param name="perPage">Optional page size.</param>
    /// <param name="accountId">Workspace account; falls back to the client default.</param>
    /// <param name="sort">Sort by <c>name</c> or <c>updated_at</c>; prefix with <c>-</c> for descending. The API defaults to <c>-updated_at</c> and ignores unknown values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of matching documents and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<DocumentListItem>> SearchAsync(
        string? search,
        string? status,
        int? page,
        int? perPage,
        string? accountId,
        string? sort,
        CancellationToken cancellationToken)
    {
        var query = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(search)) query["search"] = search;
        if (!string.IsNullOrWhiteSpace(status)) query["status"] = status;
        if (page is int p) query["page"] = p.ToString();
        if (perPage is int pp) query["per-page"] = pp.ToString();
        if (!string.IsNullOrWhiteSpace(sort)) query["sort"] = sort;

        return SearchWithOptionsAsync(query, accountId, cancellationToken);
    }

    /// <summary><c>GET /documents/{document_id}/download/{artifact_name}</c> — download a document artifact.</summary>
    /// <param name="documentId">Document whose artifact to download.</param>
    /// <param name="artifactName">Which artifact to download — <c>original</c>, <c>certificated</c>, <c>certificate-page</c>, <c>pades</c>, or <c>bundle</c> (see <see cref="DocumentArtifactNames"/>); defaults to <c>certificated</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw artifact bytes.</returns>
    public Task<byte[]> DownloadAsync(
        string documentId,
        string artifactName = DocumentArtifactNames.Certificated,
        CancellationToken cancellationToken = default)
    {
        var id = PathSegment(documentId, "Document ID");
        var artifact = PathSegment(artifactName, "Artifact name");
        return CallBinaryAsync($"documents/{id}/download/{artifact}", HttpMethod.Get, cancellationToken);
    }

    /// <summary><c>GET /documents/{document_id}/thumbnail</c> — download the first-page thumbnail image.</summary>
    /// <param name="documentId">Document whose thumbnail to download.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw thumbnail image bytes.</returns>
    public Task<byte[]> ThumbnailAsync(string documentId, CancellationToken cancellationToken = default) =>
        ThumbnailWithOptionsAsync(documentId, signed: false, cancellationToken);

    /// <summary><c>GET /documents/{document_id}/pages/{page_id}/download</c> — download a single page rendering.</summary>
    /// <param name="documentId">Document that owns the page.</param>
    /// <param name="pageId">Page whose rendering to download.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw page image bytes.</returns>
    public Task<byte[]> DownloadPageAsync(
        string documentId,
        string pageId,
        CancellationToken cancellationToken = default) =>
        DownloadPageWithOptionsAsync(documentId, pageId, signed: false, cancellationToken);

    /// <summary><c>GET /documents/{documentId}/activities</c> — fetch the timeline of events recorded against this document.</summary>
    /// <param name="documentId">Document whose activity timeline to fetch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document's activity timeline.</returns>
    public async Task<IReadOnlyList<DocumentActivity>> ActivitiesAsync(
        string documentId,
        CancellationToken cancellationToken = default) =>
        (await ActivitiesAsync(documentId, null, cancellationToken).ConfigureAwait(false)).Data;

    /// <summary><c>GET /documents/{documentId}/activities</c> — fetch a page of document activity with its pagination metadata.</summary>
    /// <param name="documentId">Document whose activity timeline to fetch.</param>
    /// <param name="parameters">Optional sort order and pagination. The API returns newest activity first by default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of activity records and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<DocumentActivity>> ActivitiesAsync(
        string documentId,
        DocumentActivityListParams? parameters,
        CancellationToken cancellationToken)
    {
        var id = PathSegment(documentId, "Document ID");
        var query = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(parameters?.Sort)) query["sort"] = parameters.Sort;
        if (parameters?.Page is int page) query["page"] = page.ToString();
        if (parameters?.PerPage is int perPage) query["per-page"] = perPage.ToString();
        return CallListAsync<DocumentActivity>(
            $"documents/{id}/activities",
            query,
            cancellationToken);
    }

    /// <summary>
    /// Convenience helper: poll <see cref="GetAsync"/> until the document reaches
    /// a ready status (<c>metadata_ready</c>, <c>pending_signature</c>,
    /// <c>pending_identity_review</c>, <c>certificating</c>, or <c>certificated</c>), throws if it
    /// reaches a terminal status (<c>failed</c>, <c>rejected_by_signer</c>, <c>rejected_by_user</c>,
    /// or <c>expired</c>), or throws on timeout.
    /// </summary>
    /// <param name="documentId">Document to poll.</param>
    /// <param name="maxWait">Maximum time to wait before throwing on timeout (default 30 seconds).</param>
    /// <param name="pollInterval">Delay between status polls (default 2 seconds). A longer <c>Retry-After</c> from the API takes precedence.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document after it reaches a ready status.</returns>
    public async Task<DocumentDetails> WaitUntilReadyAsync(
        string documentId,
        TimeSpan? maxWait = null,
        TimeSpan? pollInterval = null,
        CancellationToken cancellationToken = default)
    {
        var id = RequireId(documentId, "Document ID");
        var wait = maxWait ?? TimeSpan.FromSeconds(30);
        var interval = pollInterval ?? TimeSpan.FromSeconds(2);
        if (wait <= TimeSpan.Zero)
            throw new ValidationException("Maximum wait must be greater than zero.");
        if (interval <= TimeSpan.Zero)
            throw new ValidationException("Poll interval must be greater than zero.");

        var attempts = 0;
        Exception? lastTransientError = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(wait);

        try
        {
            while (true)
            {
                attempts++;
                var delay = interval;

                try
                {
                    var details = await GetAsync(id, deadline.Token).ConfigureAwait(false);
                    lastTransientError = null;
                    if (ReadyStatuses.Contains(details.Status)) return details;
                    if (FailedStatuses.Contains(details.Status))
                        throw new ValidationException($"Document reached terminal status: {details.Status}");
                }
                catch (NetworkException ex) { lastTransientError = ex; }
                catch (ApiException ex) when (ex.StatusCode is 404 or 429 || ex.StatusCode >= 500)
                {
                    lastTransientError = ex;
                    if (ex.RetryAfter > interval) delay = ex.RetryAfter.Value;
                }

                await Task.Delay(delay, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var details = new Dictionary<string, object?>
            {
                ["documentId"] = id,
                ["attempts"] = attempts,
            };
            if (lastTransientError is null)
                throw new ValidationException("Timeout waiting for document to be ready.", details);

            throw new ValidationException(
                "Timeout waiting for document to be ready.",
                details,
                lastTransientError);
        }
    }

    /// <summary>Convenience helper: returns true if the document is fully signed by every signer.</summary>
    /// <param name="documentId">Document to inspect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when every signer has completed signing; otherwise <see langword="false"/>.</returns>
    public async Task<bool> IsFullySignedAsync(
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var details = await GetAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (details.Status == "certificated") return true;

        var summary = details.Assignment?.Summary;
        if (summary is not null)
            return summary.SignerCount > 0 && summary.SignerCount == summary.CompletedCount;

        var signers = details.Assignment?.Signers;
        return signers is { Count: > 0 } && signers.All(s => s.Completed == true);
    }

    /// <summary>Convenience helper: returns a (signed / total / pending / percentage) snapshot.</summary>
    /// <param name="documentId">Document to inspect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document's current signing-progress snapshot.</returns>
    public async Task<SigningProgress> GetSigningProgressAsync(
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var details = await GetAsync(documentId, cancellationToken).ConfigureAwait(false);
        var summary = details.Assignment?.Summary;
        var signers = details.Assignment?.Signers;
        var total = summary?.SignerCount ?? signers?.Count ?? 0;
        var signed = summary?.CompletedCount ?? signers?.Count(s => s.Completed == true) ?? 0;
        var pending = Math.Max(total - signed, 0);
        var percentage = total > 0 ? Math.Round((double)signed / total * 10000) / 100 : 0;

        return new SigningProgress
        {
            Signed = signed,
            Total = total,
            Pending = pending,
            Percentage = percentage,
        };
    }

    /// <summary><c>POST /accounts/{account_id}/templates/{template_id}/documents</c> — create a document by binding signers to template roles.</summary>
    /// <remarks>The response starts with status <c>uploaded</c> and no assignment. Poll the document or receive webhooks: assignment creation runs in the background and can fail without charging. Templates with placed signer fields use <c>collect</c> and cannot use <c>DigitalCertificate</c>.</remarks>
    /// <param name="templateId">Template to instantiate.</param>
    /// <param name="signers">Signers bound to the template's roles.</param>
    /// <param name="options">Optional document name, message, <c>expires_at</c>, and editor-field values.</param>
    /// <param name="accountId">Workspace account to create the document in; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document created from the template.</returns>
    public Task<DocumentDetails> CreateFromTemplateAsync(
        string templateId,
        IReadOnlyList<TemplateSigner> signers,
        CreateDocumentFromTemplateOptions? options = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var template = PathSegment(templateId, "Template ID");
        var account = AccountId(accountId);
        ArgumentNullException.ThrowIfNull(signers);

        var body = new Dictionary<string, object?> { ["signers"] = BuildTemplateSigners(signers, false) };

        if (options?.TeamId is not null) body["team_id"] = RequireId(options.TeamId, "Team ID");
        if (options?.Name is not null) body["name"] = options.Name;
        if (options?.Message is not null) body["message"] = options.Message;
        if (AssignmentResource.Expiration(options?.ExpiresAt, options?.ExpiresAtUnixSeconds) is { } expiration)
            body["expires_at"] = expiration;
        if (options?.EditorFields is not null)
        {
            foreach (var field in options.EditorFields)
            {
                if (field is null || string.IsNullOrWhiteSpace(field.FieldId))
                    throw new ValidationException("Template editor field ID is required.");
            }

            body["editor_fields"] = options.EditorFields.Select(field => new Dictionary<string, object?>
            {
                ["field_id"] = field.FieldId,
                ["value"] = (field.Value, field.NumberValue, field.CheckboxValue) switch
                {
                    (string text, null, null) => text,
                    (null, decimal number, null) => number,
                    (null, null, true) => true,
                    _ => throw new ValidationException("A template editor field value is required: exactly one text, number or true."),
                },
            }).ToList();
        }
        if (options?.Tags is not null) body["tags"] = options.Tags;
        if (options?.RequireSignatureImage is not null) body["require_signature_image"] = options.RequireSignatureImage;
        AssignmentResource.AddVisibility(body, options?.HideSigners, options?.HideSignerCount,
            signers.Select(signer => signer.VerificationMethod));
        RequireCeiling(options?.MaxTotalCredits);
        if (options?.MaxTotalCredits is not null) body["max_total_credits"] = options.MaxTotalCredits;

        return CallAsync<DocumentDetails>(
            $"accounts/{account}/templates/{template}/documents",
            HttpMethod.Post,
            body,
            cancellationToken: cancellationToken,
            idempotencyKey: options?.IdempotencyKey);
    }

    /// <summary><c>POST /accounts/{account_id}/templates/{template_id}/documents/estimate-cost</c> — preview the credit cost of <see cref="CreateFromTemplateAsync"/>.</summary>
    /// <param name="templateId">Template that would be instantiated.</param>
    /// <param name="signers">Signers that would be bound to the template's roles.</param>
    /// <param name="accountId">Workspace account context; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The estimated document and credit cost, balance information, and any blocking reason.</returns>
    public Task<AssignmentCostEstimate> EstimateCostFromTemplateAsync(
        string templateId,
        IReadOnlyList<TemplateSigner> signers,
        string? accountId = null,
        CancellationToken cancellationToken = default) =>
        EstimateCostFromTemplateWithOptionsAsync(templateId, signers, new(), accountId, cancellationToken);

    /// <summary><c>POST /accounts/{account_id}/templates/{template_id}/documents/estimate-cost</c> — preview the cost and the refusals that signer visibility settings would cause on creation.</summary>
    /// <param name="templateId">Template that would be instantiated.</param>
    /// <param name="signers">Signers that would be bound to the template's roles. Contact details are not sent.</param>
    /// <param name="options">The creation options. Only <see cref="CreateDocumentFromTemplateOptions.HideSigners"/> and <see cref="CreateDocumentFromTemplateOptions.HideSignerCount"/> affect an estimate and are sent.</param>
    /// <param name="accountId">Workspace account context; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The estimated document and credit cost, balance information, and any blocking reason.</returns>
    public Task<AssignmentCostEstimate> EstimateCostFromTemplateWithOptionsAsync(
        string templateId,
        IReadOnlyList<TemplateSigner> signers,
        CreateDocumentFromTemplateOptions options,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var template = PathSegment(templateId, "Template ID");
        var account = AccountId(accountId);
        ArgumentNullException.ThrowIfNull(signers);
        ArgumentNullException.ThrowIfNull(options);

        var body = new Dictionary<string, object?> { ["signers"] = BuildTemplateSigners(signers, true) };
        AssignmentResource.AddVisibility(body, options.HideSigners, options.HideSignerCount,
            signers.Select(signer => signer.VerificationMethod));
        return CallAsync<AssignmentCostEstimate>(
            $"accounts/{account}/templates/{template}/documents/estimate-cost",
            HttpMethod.Post,
            body,
            cancellationToken: cancellationToken);
    }

    internal static IReadOnlyList<Dictionary<string, object?>> BuildTemplateSigners(
        IReadOnlyList<TemplateSigner> signers,
        bool estimate)
    {
        return signers.Select(signer =>
        {
            if (signer is null || string.IsNullOrWhiteSpace(signer.RoleId))
                throw new ValidationException("Template role ID is required.");

            AssignmentResource.ValidateChannels(signer.VerificationMethod, signer.NotificationMethods, signer.Embedded);
            var payload = new Dictionary<string, object?> { ["role_id"] = signer.RoleId };
            if (signer.SignAs is not null) payload["sign_as"] = signer.SignAs;
            if (!estimate)
            {
                if (string.IsNullOrWhiteSpace(signer.Id))
                {
                    if (string.IsNullOrWhiteSpace(signer.Email))
                        throw new ValidationException("Signer ID or email is required when creating from a template.");
                    payload["email"] = signer.Email;
                    if (signer.Name is not null) payload["name"] = signer.Name;
                    if (signer.WhatsAppPhoneNumber is not null)
                        payload["whatsapp_phone_number"] = signer.WhatsAppPhoneNumber;
                }
                else
                    payload["id"] = signer.Id;
            }
            if (signer.Embedded.HasValue) payload["embedded"] = signer.Embedded.Value;
            if (signer.Step.HasValue) payload["step"] = signer.Step.Value;

            if (!string.IsNullOrWhiteSpace(signer.VerificationMethod))
                payload["verification_method"] = signer.VerificationMethod;
            if (signer.NotificationMethods is not null)
                payload["notification_methods"] = signer.NotificationMethods;
            return payload;
        }).ToList();
    }

    /// <summary><c>GET /documents/{signature_hash}/verify</c> — verify a signed document and return its certification details. Public: no credentials are sent.</summary>
    /// <remarks>Always answers 200: an unknown value or an unsigned document returns <c>IsValid</c> false with a message. A document erased by retention can remain valid with <c>ErasedAt</c> set.</remarks>
    /// <param name="signatureHash">The signature hash found on the signed document, or the <see cref="DocumentListItem.VerificationCode"/> printed on its certificate page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The public verification result for the supplied signature hash.</returns>
    public Task<DocumentVerificationResult> VerifyAsync(
        string signatureHash,
        CancellationToken cancellationToken = default)
    {
        var hash = PathSegment(signatureHash, "Signature hash");
        return CallAsync<DocumentVerificationResult>($"documents/{hash}/verify", HttpMethod.Get,
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>GET /documents/{documentId}?expand=...</c> — read workspace document details with envelope metadata.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="expand">envelope_id, envelope, or both separated by a comma.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Document details with the requested envelope information.</returns>
    public Task<DocumentDetails> GetExpandedAsync(string documentId, string expand = "envelope_id,envelope",
        CancellationToken cancellationToken = default) =>
        CallAsync<DocumentDetails>(AppendQueryString($"documents/{PathSegment(documentId, "Document ID")}",
            new Dictionary<string, string?> { ["expand"] = RequireId(expand, "Expansion") }),
            HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>GET /accounts/{accountId}/documents/search</c> — search compact document records, including an envelope_id filter.</summary>
    /// <param name="queryParams">Optional search, status, method, tags (comma-separated IDs), envelope_id, sort, page and per-page filters. Use expand=awaiting_certification for the certification wait flag.</param>
    /// <param name="accountId">Workspace; falls back to the configured default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of matching compact document records.</returns>
    public Task<PaginatedResult<DocumentListItem>> SearchWithOptionsAsync(IDictionary<string, string?>? queryParams = null,
        string? accountId = null, CancellationToken cancellationToken = default) =>
        CallListAsync<DocumentListItem>($"accounts/{AccountId(accountId)}/documents/search", queryParams, cancellationToken);

    /// <summary><c>GET /documents/{documentId}/thumbnail?artifact=certificated</c> — read a workspace thumbnail with signatures and stamps.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="signed">Whether to render the certified artifact. Requires a certified document; 503 with Retry-After means rendering is pending.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thumbnail image bytes.</returns>
    public Task<byte[]> ThumbnailWithOptionsAsync(string documentId, bool signed, CancellationToken cancellationToken = default) =>
        CallBinaryAsync($"documents/{PathSegment(documentId, "Document ID")}/thumbnail" + (signed ? "?artifact=certificated" : ""),
            HttpMethod.Get, cancellationToken);

    /// <summary><c>GET /documents/{documentId}/pages/{pageId}/download?artifact=certificated</c> — read a workspace page with signatures and stamps.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="pageId">Original document page ID; appended certificate pages have no ID.</param>
    /// <param name="signed">Whether to render the certified artifact. Requires a certified document; 503 with Retry-After means rendering is pending.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Page image bytes. The digital certificate's visible seal is present only in the PAdES file.</returns>
    public Task<byte[]> DownloadPageWithOptionsAsync(string documentId, string pageId, bool signed, CancellationToken cancellationToken = default) =>
        CallBinaryAsync($"documents/{PathSegment(documentId, "Document ID")}/pages/{PathSegment(pageId, "Page ID")}/download" +
            (signed ? "?artifact=certificated" : ""), HttpMethod.Get, cancellationToken);

    /// <summary><c>GET /documents/{documentId}?signer-access-code=...</c> — read a document using only the signer's access code.</summary>
    /// <param name="documentId">A document sent to the signer.</param>
    /// <param name="signerAccessCode">Required signer credential. Workspace credentials are never sent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Document details containing only this signer's assignment items.</returns>
    public Task<DocumentDetails> GetAsSignerAsync(string documentId, string signerAccessCode, CancellationToken cancellationToken = default) =>
        CallAsync<DocumentDetails>(SignerDocumentPath(documentId, "", signerAccessCode), HttpMethod.Get,
            cancellationToken: cancellationToken, authenticate: false);

    /// <summary><c>GET /documents/{documentId}/download/{artifactName}?signer-access-code=...</c> — download the original using only the signer credential.</summary>
    /// <param name="documentId">A document sent to the signer.</param>
    /// <param name="signerAccessCode">Required signer credential. Workspace credentials are never sent.</param>
    /// <param name="artifactName">Only original is available; the API returns 403 for certified artifacts, which are sent through email or WhatsApp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Original PDF bytes.</returns>
    public Task<byte[]> DownloadAsSignerAsync(string documentId, string signerAccessCode,
        string artifactName = DocumentArtifactNames.Original, CancellationToken cancellationToken = default) =>
        CallBinaryAsync(SignerDocumentPath(documentId, $"/download/{PathSegment(artifactName, "Artifact name")}", signerAccessCode),
            HttpMethod.Get, cancellationToken, authenticate: false);

    /// <summary><c>GET /documents/{documentId}/thumbnail?signer-access-code=...</c> — read the original thumbnail using only the signer credential.</summary>
    /// <param name="documentId">A document sent to the signer.</param>
    /// <param name="signerAccessCode">Required signer credential. Workspace credentials are never sent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thumbnail image bytes; certified renders are workspace-only.</returns>
    public Task<byte[]> ThumbnailAsSignerAsync(string documentId, string signerAccessCode, CancellationToken cancellationToken = default) =>
        CallBinaryAsync(SignerDocumentPath(documentId, "/thumbnail", signerAccessCode), HttpMethod.Get,
            cancellationToken, authenticate: false);

    /// <summary><c>GET /documents/{documentId}/pages/{pageId}/download?signer-access-code=...</c> — read an original page using only the signer credential.</summary>
    /// <param name="documentId">A document sent to the signer.</param>
    /// <param name="pageId">Page identifier.</param>
    /// <param name="signerAccessCode">Required signer credential. Workspace credentials are never sent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Page image bytes; certified renders are workspace-only.</returns>
    public Task<byte[]> DownloadPageAsSignerAsync(string documentId, string pageId, string signerAccessCode,
        CancellationToken cancellationToken = default) =>
        CallBinaryAsync(SignerDocumentPath(documentId, $"/pages/{PathSegment(pageId, "Page ID")}/download", signerAccessCode),
            HttpMethod.Get, cancellationToken, authenticate: false);

    private static string SignerDocumentPath(string documentId, string suffix, string signerAccessCode) =>
        AppendQueryString($"documents/{PathSegment(documentId, "Document ID")}{suffix}",
            AccessCodeQuery(RequireId(signerAccessCode, "Signer access code")));

    /// <summary><c>GET /documents/{documentId}/watchers</c> — list contacts following the document without signing. API key/user session only.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Watchers in their configured order, excluding deleted contacts.</returns>
    public Task<IReadOnlyList<Signer>> ListWatchersAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallListBodyAsync<Signer>($"documents/{PathSegment(documentId, "Document ID")}/watchers",
            HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>PUT /documents/{documentId}/watchers</c> — replace up to ten workspace contacts who receive an email when the document ends. Empty clears; closed documents refuse changes. API key/user session only.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="watcherIds">Existing contacts with email addresses. Watchers receive no document link or file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document's updated watchers.</returns>
    public Task<IReadOnlyList<Signer>> SetWatchersAsync(string documentId, IReadOnlyList<string> watcherIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(watcherIds);
        if (watcherIds.Count > 10 || watcherIds.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("Provide at most ten nonempty watcher IDs.");
        return CallListBodyAsync<Signer>($"documents/{PathSegment(documentId, "Document ID")}/watchers",
            HttpMethod.Put, new { watcher_ids = watcherIds }, cancellationToken);
    }

}
