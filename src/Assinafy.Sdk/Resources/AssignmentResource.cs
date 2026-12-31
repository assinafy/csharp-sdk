using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Assignments resource: create requests, estimate costs, resend, expiration, and account-facing identity reviews.</summary>
public sealed class AssignmentResource : BaseResource
{
    internal AssignmentResource(HttpClient http, string? defaultAccountId = null, Action<HttpRequestMessage>? authenticate = null)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>GET /documents/{documentId}/signers/{signerId}/replacement</c> — preview the ordered pending documents, required channels and invitation credits.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="signerId">Outgoing participant ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The API preview data as JSON. No invitation is sent.</returns>
    public Task<JsonElement> PreviewReplacementAsync(string documentId, string signerId, CancellationToken cancellationToken = default) =>
        CallAsync<JsonElement>(ReplacementPath(documentId, signerId), HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>GET /documents/{documentId}/signers/{signerId}/replacement</c> — read the ordered pending documents, required channels and invitation credits as a typed preview.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="signerId">Outgoing participant ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The replacement preview. No invitation is sent.</returns>
    public Task<SignerReplacementPreview> GetReplacementPreviewAsync(string documentId, string signerId, CancellationToken cancellationToken = default) =>
        CallAsync<SignerReplacementPreview>(ReplacementPath(documentId, signerId), HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>POST /documents/{documentId}/signers/{signerId}/replacement</c> — replace the pending participant and preserve signatures and fields. Read a fresh preview on 409.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="signerId">Outgoing participant ID.</param>
    /// <param name="request">Ordered pending IDs, incoming contact ID, reason and optional invitation credit ceiling.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The API replacement data as JSON, an empty array.</returns>
    public Task<JsonElement> ReplaceSignerAsync(string documentId, string signerId, ReplaceSignerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireId(request.SignerId, "Replacement signer ID");
        RequireCeiling(request.MaxTotalCredits);
        ValidateTransfer(request.DocumentIds, request.Reason);
        return CallAsync<JsonElement>(ReplacementPath(documentId, signerId), HttpMethod.Post, request, cancellationToken);
    }

    private static string ReplacementPath(string documentId, string signerId) =>
        $"documents/{PathSegment(documentId, "Document ID")}/signers/{PathSegment(signerId, "Signer ID")}/replacement";

    internal static void ValidateTransfer(IReadOnlyList<string> documentIds, string reason)
    {
        if (documentIds is not { Count: > 0 } || documentIds.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("Pending document IDs are required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.EnumerateRunes().Count() > 255)
            throw new ValidationException("A reason of up to 255 characters is required.");
    }

    /// <summary>
    /// <c>GET /assignments</c> — list workspace assignments, oldest first by default.
    /// Sends the explicit or configured account ID; an OAuth token can supply its bound workspace
    /// when neither is set. Non-OAuth requests require an account ID.
    /// </summary>
    /// <param name="parameters">Optional workspace ID, sort order, and pagination (<c>page</c>, <c>per-page</c>).</param>
    /// <param name="accountId">Workspace ID; overrides the parameter object's account ID, then falls back to the configured default or the OAuth token's workspace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested page of assignments and any pagination metadata returned by the API.</returns>
    public Task<PaginatedResult<Assignment>> ListAsync(
        AssignmentListParams? parameters = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new Dictionary<string, string?>();
        var account = accountId ?? parameters?.AccountId ?? DefaultAccountId;
        if (account is not null) query["accountId"] = RequireId(account, "Account ID");
        if (!string.IsNullOrWhiteSpace(parameters?.Sort)) query["sort"] = parameters.Sort;
        if (parameters?.Page is int page) query["page"] = page.ToString();
        if (parameters?.PerPage is int perPage) query["per-page"] = perPage.ToString();

        return CallListAsync<Assignment>("assignments", query, cancellationToken);
    }

    /// <summary><c>POST /documents/{document_id}/assignments</c> — create a signature assignment binding signers to a document.</summary>
    /// <remarks>Use exactly one Email or Whatsapp notification per signer, coupled to the verification method. Digital-certificate and biometric verification add a per-signer charge. A digital-certificate signer must be alone in its signing step. When steps are supplied, all signers need a step and the sequence must be contiguous from one.
    /// A document takes one assignment: a create repeated after a lost response answers 400 and charges nothing, so read the document to see whether the first request went through.
    /// A free workspace that exceeds its signer limit answers 403 <c>FreePlanSignerLimit</c>; a verification or notification method outside the plan answers 403 <c>PlanRestricted</c>.
    /// On a free plan whose daily signer e-mail limit has no room, the API answers 429 <c>FreePlanEmailLimit</c> with <c>Retry-After</c>.</remarks>
    /// <param name="documentId">Document to attach the assignment to.</param>
    /// <param name="request">Assignment configuration: <c>method</c> (<c>virtual</c> or <c>collect</c>, see <see cref="AssignmentMethods"/>; defaults to <c>virtual</c>), the signers, and optional message, <c>expires_at</c>, automatic reminder cadence, copy receivers, and entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created assignment.</returns>
    /// <exception cref="ValidationException">A <c>DigitalCertificate</c> signer is combined with a method other than <c>virtual</c>; <see cref="ValidationException.Code"/> is <c>digital_certificate_requires_virtual</c>.</exception>
    public Task<Assignment> CreateAsync(
        string documentId,
        CreateAssignmentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = PathSegment(documentId, "Document ID");

        return CallAsync<Assignment>(
            $"documents/{document}/assignments",
            HttpMethod.Post,
            BuildPayload(request),
            cancellationToken: cancellationToken,
            idempotencyKey: request.IdempotencyKey);
    }

    /// <summary><c>POST /documents/{documentId}/assignments/estimate-cost</c> — preview the credit cost of <see cref="CreateAsync"/> before committing.</summary>
    /// <remarks>For a single charge across two capacities, include the same contact ID and a distinct capacity on each entry. Checks methods and plan limits for the supplied signers: exceeding a free workspace's signer limit answers 403 <c>FreePlanSignerLimit</c>, and a method outside the plan answers 403 <c>PlanRestricted</c>.</remarks>
    /// <param name="documentId">Document the assignment would target.</param>
    /// <param name="request">Same shape as <see cref="CreateAsync"/>; for estimation, explicit signers are required but their <c>id</c> may be omitted.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The estimated document and credit cost, balance information, and any blocking reason.</returns>
    /// <exception cref="ValidationException">A <c>DigitalCertificate</c> signer is combined with a method other than <c>virtual</c>; <see cref="ValidationException.Code"/> is <c>digital_certificate_requires_virtual</c>.</exception>
    public Task<AssignmentCostEstimate> EstimateCostAsync(
        string documentId,
        CreateAssignmentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = PathSegment(documentId, "Document ID");

        return CallAsync<AssignmentCostEstimate>(
            $"documents/{document}/assignments/estimate-cost",
            HttpMethod.Post,
            BuildEstimatePayload(request),
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /documents/{documentId}/assignments/{assignmentId}/reset-expiration</c> — set or clear the assignment's expiration date.</summary>
    /// <remarks>
    /// Request body: <c>{ "expires_at": "2026-12-31T23:59:59Z" }</c> or <c>{ "expires_at": null }</c>.
    /// The key is always sent: a date must be at least one hour in the future, and <see langword="null"/>
    /// removes the expiration. Not allowed once the document is closed (<c>400</c>).
    /// Response <c>data</c>: the updated <see cref="Assignment"/>. If checking the e-mail limit
    /// fails with 503, read the assignment before acting again. The new deadline may already be saved.
    /// </remarks>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment whose expiration to change.</param>
    /// <param name="expiresAt">ISO 8601 date or date-time, or Unix seconds as text. Null, empty text or zero clears expiration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The assignment with its updated expiration.</returns>
    public Task<Assignment> ResetExpirationAsync(
        string documentId,
        string assignmentId,
        string? expiresAt,
        CancellationToken cancellationToken = default)
    {
        if (expiresAt is { Length: > 0 })
            ArgumentException.ThrowIfNullOrWhiteSpace(expiresAt);
        return ResetExpirationCoreAsync(documentId, assignmentId, expiresAt, cancellationToken);
    }

    /// <summary><c>PUT /documents/{documentId}/assignments/{assignmentId}/reset-expiration</c> — set a Unix deadline or clear it with zero.</summary>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment whose expiration to change.</param>
    /// <param name="expiresAtUnixSeconds">Unix seconds at least one hour ahead, at most 4294967295, or zero.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The assignment with its updated expiration.</returns>
    public Task<Assignment> ResetExpirationUnixSecondsAsync(string documentId, string assignmentId,
        long expiresAtUnixSeconds, CancellationToken cancellationToken = default) =>
        ResetExpirationCoreAsync(documentId, assignmentId, expiresAtUnixSeconds, cancellationToken);

    private Task<Assignment> ResetExpirationCoreAsync(string documentId, string assignmentId,
        object? expiresAt, CancellationToken cancellationToken)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");

        return CallAsync<Assignment>(
            $"documents/{document}/assignments/{assignment}/reset-expiration",
            HttpMethod.Put,
            new Dictionary<string, object?> { ["expires_at"] = expiresAt },
            cancellationToken: cancellationToken);
    }

    /// <summary><c>PUT /documents/{documentId}/assignments/{assignmentId}/signers/{signerId}/resend</c> — resend the signature notification (email or WhatsApp) to a signer who has not signed yet, while the document is pending signature. Paid notification methods are charged for each message sent.</summary>
    /// <remarks>Refused with 400 when the signer was reminded less than 2 minutes ago or is being reminded now, the workspace already reminded them 10 times within 24 hours, the deadline (<c>expires_at</c>) has passed, the signer waits for an earlier signing step, their identity check was declined or abandoned (they need a new assignment), or the account lacks credits for the reminder.</remarks>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment the signer belongs to.</param>
    /// <param name="signerId">Signer to re-notify.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification result, including the document and signer IDs and whether it was sent.</returns>
    public Task<ResendNotificationResult> ResendNotificationAsync(
        string documentId,
        string assignmentId,
        string signerId,
        CancellationToken cancellationToken = default)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");
        var signer = PathSegment(signerId, "Signer ID");

        return CallAsync<ResendNotificationResult>(
            $"documents/{document}/assignments/{assignment}/signers/{signer}/resend",
            HttpMethod.Put,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>POST /documents/{documentId}/assignments/{assignmentId}/signers/{signerId}/estimate-resend-cost</c> — preview the credit cost of <see cref="ResendNotificationAsync"/>.</summary>
    /// <remarks>Does not check whether the reminder would be accepted now: the reminder itself refuses a document past its deadline, or a signer reminded too recently or too often (400).</remarks>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment the signer belongs to.</param>
    /// <param name="signerId">Signer whose resend cost to estimate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The total credits, their breakdown, the credit balance, and whether it is sufficient.</returns>
    public Task<ResendCostEstimate> EstimateResendCostAsync(
        string documentId,
        string assignmentId,
        string signerId,
        CancellationToken cancellationToken = default)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");
        var signer = PathSegment(signerId, "Signer ID");

        return CallAsync<ResendCostEstimate>(
            $"documents/{document}/assignments/{assignment}/signers/{signer}/estimate-resend-cost",
            HttpMethod.Post,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /documents/{documentId}/assignments/{assignmentId}/whatsapp-notifications</c> — list the rendered WhatsApp template messages dispatched for an assignment.</summary>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment whose WhatsApp notifications to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rendered WhatsApp notifications sent for the assignment.</returns>
    public async Task<IReadOnlyList<WhatsAppNotification>> ListWhatsAppNotificationsAsync(
        string documentId,
        string assignmentId,
        CancellationToken cancellationToken = default)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");

        return await CallListBodyAsync<WhatsAppNotification>(
            $"documents/{document}/assignments/{assignment}/whatsapp-notifications",
            HttpMethod.Get,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>GET /documents/{documentId}/assignments/{assignmentId}/signers/{signerId}/identity-verification</c> — get the account-facing identity review, evidence summary, checks, and available image names.</summary>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment containing the signer.</param>
    /// <param name="signerId">Signer whose verification to review.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The review summary; directly approved verifications have no evidence here. Returns 404 when no verification exists.</returns>
    public Task<SignerIdentityReview> GetIdentityReviewAsync(
        string documentId,
        string assignmentId,
        string signerId,
        CancellationToken cancellationToken = default) =>
        CallAsync<SignerIdentityReview>(
            IdentityReviewPath(documentId, assignmentId, signerId),
            HttpMethod.Get,
            cancellationToken: cancellationToken);

    /// <summary><c>GET /documents/{documentId}/assignments/{assignmentId}/signers/{signerId}/identity-verification/images/{name}</c> — fetch evidence directly from the provider while the verification is InReview. Returns 404 after a decision. Third-party OAuth applications cannot fetch evidence.</summary>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment containing the signer.</param>
    /// <param name="signerId">Signer whose evidence to fetch.</param>
    /// <param name="name">An entry from the review's Images: document_front, document_back, document_pdf, or face.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>JPEG, PNG, or PDF bytes. The API sends Cache-Control: no-store; handle these sensitive bytes without caching or logging.</returns>
    public Task<byte[]> DownloadIdentityReviewImageAsync(
        string documentId,
        string assignmentId,
        string signerId,
        string name,
        CancellationToken cancellationToken = default) =>
        CallBinaryAsync(
            $"{IdentityReviewPath(documentId, assignmentId, signerId)}/images/{PathSegment(name, "Image name")}",
            HttpMethod.Get,
            cancellationToken);

    /// <summary><c>POST /documents/{documentId}/assignments/{assignmentId}/signers/{signerId}/identity-verification/review</c> — approve or reject an InReview verification on a pending_signature or pending_identity_review document.</summary>
    /// <remarks>Approval permits certification once all signers have signed and all reviews are approved. Rejection cancels the document as rejected_by_user and notifies signers and copy receivers. The signer receives no separate decision message. Requires an API key or user session; third-party OAuth applications cannot decide reviews.</remarks>
    /// <param name="documentId">Document that owns the assignment.</param>
    /// <param name="assignmentId">Assignment containing the signer.</param>
    /// <param name="signerId">Signer whose identity to review.</param>
    /// <param name="request">Approved or Rejected decision and an optional private note of up to 2000 characters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated identity review, including reviewer, note, and decision timestamps.</returns>
    public Task<SignerIdentityReview> DecideIdentityReviewAsync(
        string documentId,
        string assignmentId,
        string signerId,
        DecideIdentityReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Decision is not ("Approved" or "Rejected"))
            throw new ValidationException("Identity review decision must be Approved or Rejected.");
        if (request.Note is not null && request.Note.EnumerateRunes().Count() > 2000)
            throw new ValidationException("Identity review note must not exceed 2000 characters.");

        return CallAsync<SignerIdentityReview>(
            $"{IdentityReviewPath(documentId, assignmentId, signerId)}/review",
            HttpMethod.Post,
            request,
            cancellationToken: cancellationToken);
    }

    private static string IdentityReviewPath(string documentId, string assignmentId, string signerId) =>
        $"documents/{PathSegment(documentId, "Document ID")}/assignments/{PathSegment(assignmentId, "Assignment ID")}/signers/{PathSegment(signerId, "Signer ID")}/identity-verification";

    /// <summary><c>GET /documents/{documentId}/signer-capacities</c> — read capacities in assignment signer order; empty before assignment. Requires documents:read.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The capacities fixed at assignment creation.</returns>
    public Task<IReadOnlyList<SignerCapacity>> GetSignerCapacitiesAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallListBodyAsync<SignerCapacity>($"documents/{PathSegment(documentId, "Document ID")}/signer-capacities",
            HttpMethod.Get, cancellationToken: cancellationToken);

    /// <summary><c>GET /documents/{documentId}/notification-history</c> — read each signer's delivery and open times; empty before assignment. Requires documents:read.</summary>
    /// <param name="documentId">Document identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Notification attempts per signer. Opens are hints, not proof of reading.</returns>
    public Task<IReadOnlyList<SignerNotificationHistory>> GetNotificationHistoryAsync(string documentId, CancellationToken cancellationToken = default) =>
        CallListBodyAsync<SignerNotificationHistory>($"documents/{PathSegment(documentId, "Document ID")}/notification-history",
            HttpMethod.Get, cancellationToken: cancellationToken);

    internal static void ValidateApprovers(IReadOnlyList<AssignmentApprover>? approvers)
    {
        if (approvers is null) return;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var approver in approvers)
        {
            if (approver is null || !ids.Add(RequireId(approver.Id, "Approver ID").TrimEnd()))
                throw new ValidationException("Approvers must be distinct contacts.");
            if (approver.VerificationMethod is not (null or SignerChannels.Email or SignerChannels.Whatsapp))
                throw new ValidationException("Approvers must use Email or Whatsapp.");
        }
    }

    private static void AddWorkflowFields(Dictionary<string, object?> body, CreateAssignmentRequest request)
    {
        ValidateApprovers(request.Approvers);
        if (request.Entries?.Count > 0) body["entries"] = request.Entries;
        if (request.Approvers is not null) body["approvers"] = request.Approvers;
        if (request.AllowHandoff.HasValue) body["allow_handoff"] = request.AllowHandoff;
        AddVisibility(body, request.HideSigners, request.HideSignerCount,
            request.Signers?.Select(signer => signer.VerificationMethod) ?? []);
    }

    internal static void AddVisibility(Dictionary<string, object?> body, bool? hideSigners, bool? hideSignerCount,
        IEnumerable<string?> verificationMethods)
    {
        ValidateVisibility(hideSigners, hideSignerCount, verificationMethods);
        if (hideSigners.HasValue) body["hide_signers"] = hideSigners;
        if (hideSignerCount.HasValue) body["hide_signer_count"] = hideSignerCount;
    }

    internal static void ValidateVisibility(bool? hideSigners, bool? hideSignerCount, IEnumerable<string?> verificationMethods)
    {
        if (hideSigners == true && verificationMethods.Contains(SignerChannels.DigitalCertificate))
            throw new ValidationException("Signers cannot be hidden when one uses DigitalCertificate.");
        if (hideSignerCount == true && hideSigners != true)
            throw new ValidationException("Hiding the signer count requires hiding the signers.");
    }

    internal static Dictionary<string, object?> BuildPayload(CreateAssignmentRequest request)
    {
        var signerRefs = ExtractSignerRefs(request);
        ValidateDigitalCertificateMethod(request.Method, signerRefs.Select(signer => signer.VerificationMethod));
        var collect = request.Method == AssignmentMethods.Collect;
        ValidateEntries(request.Entries, requireDisplaySettings: collect);
        if (collect && request.Entries?.Any(entry => entry.Fields.Count > 0) != true)
            throw new ValidationException("Collect assignments require at least one field.");
        if (!collect && signerRefs.Count == 0)
            throw new ValidationException("At least one signer is required.");
        if (signerRefs.Count == 0 && request.Approvers?.Count > 0)
            throw new ValidationException("Assignments with approvers must list at least one signer.");

        ValidateSigners(signerRefs, collect ? request.Entries : null);

        var body = new Dictionary<string, object?> { ["method"] = request.Method ?? AssignmentMethods.Virtual };
        if (signerRefs.Count > 0) body["signers"] = signerRefs;

        RequireCeiling(request.MaxTotalCredits);
        if (request.MaxTotalCredits is not null) body["max_total_credits"] = request.MaxTotalCredits;
        if (request.Message is not null) body["message"] = request.Message;
        if (Expiration(request.ExpiresAt, request.ExpiresAtUnixSeconds) is { } expiration)
            body["expires_at"] = expiration;
        if (request.RequireScrollToEnd.HasValue) body["require_scroll_to_end"] = request.RequireScrollToEnd;
        if (request.RequireSignatureImage.HasValue) body["require_signature_image"] = request.RequireSignatureImage;
        if (request.Reminder is not null) body["reminder"] = request.Reminder;
        if (request.CopyReceivers?.Length > 0) body["copy_receiver_ids"] = request.CopyReceivers;
        AddWorkflowFields(body, request);

        return body;
    }

    internal static object? Expiration(string? text, long? seconds) =>
        text is not null && seconds is not null
            ? throw new ValidationException("Specify only one assignment expiration.")
            : (object?)seconds ?? text;

    internal static Dictionary<string, object?> BuildEstimatePayload(CreateAssignmentRequest request)
    {
        ValidateEntries(request.Entries);

        // Estimates price each signer explicitly, even when collect creation infers field owners.
        var signerRefs = ExtractSignerRefs(request);
        if (signerRefs.Count == 0)
            throw new ValidationException("At least one signer is required for a cost estimate.");
        ValidateDigitalCertificateMethod(request.Method, signerRefs.Select(signer => signer.VerificationMethod));

        var body = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(request.Method)) body["method"] = request.Method;
        body["signers"] = signerRefs;
        AddWorkflowFields(body, request);
        return body;
    }

    internal static void ValidateSigners(IReadOnlyList<SignerRef> signers, IReadOnlyList<AssignmentEntry>? entries = null)
    {
        var contacts = signers.ToLookup(s => RequireId(s.Id, "Signer ID").TrimEnd(), StringComparer.OrdinalIgnoreCase);
        var fields = entries?.SelectMany(e => e.Fields).ToLookup(f => f.SignerId.TrimEnd(), StringComparer.OrdinalIgnoreCase);
        foreach (var contact in contacts)
        {
            if (fields is not null && !fields[contact.Key].Any())
                throw new ValidationException("Each listed signer must own a field.");
            if (contact.Count() == 1) continue;

            if (contact.ToArray() is not [var first, var second] || first.Id != second.Id || first.Id != contact.Key ||
                string.IsNullOrWhiteSpace(first.SignAs) || string.IsNullOrWhiteSpace(second.SignAs) ||
                first.SignAs == second.SignAs || Settings(first) != Settings(second))
                throw new ValidationException("A repeated contact requires two distinct capacities and matching signing settings.");

            if (fields is not null && !fields[contact.Key].Select(f => f.SignAs).ToHashSet().SetEquals([first.SignAs, second.SignAs]))
                throw new ValidationException("Each field must name a listed capacity and each capacity must own a field.");
        }

        ValidateSteps(contacts.Select(group => group.First()).Select(s => (s.Step, s.VerificationMethod)));

        static (string, string, int?, bool) Settings(SignerRef signer)
        {
            var channel = signer.NotificationMethods?.FirstOrDefault() ??
                (signer.VerificationMethod == SignerChannels.Whatsapp ? SignerChannels.Whatsapp : SignerChannels.Email);
            return (signer.VerificationMethod ?? channel, channel, signer.Step, signer.Embedded ?? false);
        }
    }

    internal static void ValidateSteps(IEnumerable<(int? Step, string? VerificationMethod)> signers)
    {
        var steps = signers.GroupBy(signer => signer.Step).ToList();
        if (steps.Any(step => step.Key.HasValue) && steps.Any(step => step.Key is null or < 1 || step.Key > steps.Count))
            throw new ValidationException("Specify every signing step, starting at one without gaps.");
        if (steps.Any(step => step.Count() > 1 && step.Any(s => s.VerificationMethod == SignerChannels.DigitalCertificate)))
            throw new ValidationException("A certificate signer must be alone in its signing step.");
    }

    internal static void ValidateDigitalCertificateMethod(
        string? method,
        IEnumerable<string?> verificationMethods)
    {
        if (!string.Equals(method ?? AssignmentMethods.Virtual, AssignmentMethods.Virtual, StringComparison.Ordinal) &&
            verificationMethods.Contains(SignerChannels.DigitalCertificate))
            throw new ValidationException(
                "DigitalCertificate signers require a virtual assignment.",
                new Dictionary<string, object?> { ["code"] = "digital_certificate_requires_virtual" });
    }

    internal static void ValidateEntries(IReadOnlyList<AssignmentEntry>? entries, bool requireDisplaySettings = false)
    {
        if (entries is null) return;

        foreach (var entry in entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.PageId))
                throw new ValidationException("Assignment entry page ID is required.");

            if (entry.Fields is null)
                throw new ValidationException("Assignment entry fields are required.");

            foreach (var field in entry.Fields)
            {
                if (field is null || string.IsNullOrWhiteSpace(field.SignerId) || string.IsNullOrWhiteSpace(field.FieldId))
                    throw new ValidationException("Assignment entry signer and field IDs are required.");

                var settings = field.DisplaySettings;
                if (settings is null && requireDisplaySettings)
                    throw new ValidationException("Entry fields require display settings.");
                if (settings is not null &&
                    (!double.IsFinite(settings.Left) || settings.Left < 0 ||
                     !double.IsFinite(settings.Top) || settings.Top < 0 ||
                     !double.IsFinite(settings.Width) || settings.Width <= 0 ||
                     !double.IsFinite(settings.Height) || settings.Height <= 0 ||
                     !double.IsFinite(settings.FontSize) || settings.FontSize <= 0))
                    throw new ValidationException("Display settings require non-negative left/top and positive width/height/font size.");
            }
        }
    }

    private static List<SignerRef> ExtractSignerRefs(CreateAssignmentRequest request)
    {
        if (request.Signers?.Count > 0)
        {
            foreach (var signer in request.Signers)
            {
                if (signer is null)
                    throw new ValidationException("Signer references must not contain null entries.");
                ValidateChannels(signer.VerificationMethod, signer.NotificationMethods, signer.Embedded);
            }
            return request.Signers;
        }

        if (request.SignerIds?.Length > 0)
            return request.SignerIds.Select(id => (SignerRef)id).ToList();

        return [];
    }

    internal static void ValidateChannels(string? verification, IReadOnlyList<string>? notifications, bool? embedded)
    {
        if (verification is not (null or SignerChannels.Email or SignerChannels.Whatsapp or
            SignerChannels.DigitalCertificate or SignerChannels.IdDocumentFaceMatchBasic))
            throw new ValidationException("Unknown signer verification method.");
        if (notifications is { Count: > 1 } or [not (SignerChannels.Email or SignerChannels.Whatsapp)])
            throw new ValidationException("Use at most one Email or Whatsapp notification.");
        if (notifications is [var channel] && verification is (SignerChannels.Email or SignerChannels.Whatsapp) && verification != channel)
            throw new ValidationException("The notification must match the verification method.");
        if (embedded == true && verification is SignerChannels.DigitalCertificate or SignerChannels.IdDocumentFaceMatchBasic)
            throw new ValidationException("Embedded signing requires Email or Whatsapp verification.");
    }
}
