using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Signer-facing document access, signing, declining, certificate signing, and public downloads.</summary>
public sealed class SigningResource : BaseResource
{
    internal SigningResource(HttpClient http, Action<HttpRequestMessage>? authenticate = null)
        : base(http, authenticate: authenticate) { }

    /// <summary><c>GET /signers/workflow</c> — read the verified participant's role and handoff scope using only the signer access code.</summary>
    /// <param name="signerAccessCode">Required participant access code. No workspace credentials are sent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Participant role and the handoff scope, if available.</returns>
    public Task<SignerWorkflow> GetWorkflowAsync(string signerAccessCode, CancellationToken cancellationToken = default) =>
        CallAsync<SignerWorkflow>(WorkflowPath("workflow", signerAccessCode), HttpMethod.Get,
            cancellationToken: cancellationToken, authenticate: false);

    /// <summary><c>POST /signers/approve</c> — record a verified approver's decision without signing. Set scrolledToEnd only after scrolling. Use DeclineAsync to reject.</summary>
    /// <param name="signerAccessCode">Required participant access code. No workspace credentials are sent.</param>
    /// <param name="scrolledToEnd">Whether the approver has reached the end of the document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completes when the review is recorded. A stale review returns 409.</returns>
    public Task ApproveAsync(string signerAccessCode, bool scrolledToEnd = false, CancellationToken cancellationToken = default) =>
        CallVoidAsync(WorkflowPath("approve", signerAccessCode), HttpMethod.Post, new { scrolledToEnd },
            cancellationToken, authenticate: false);

    /// <summary><c>POST /signers/handoff</c> — transfer pending documents once at the original channel prices. Success expires old pending links. Refresh the workflow on 409.</summary>
    /// <param name="signerAccessCode">Required participant access code. No workspace credentials are sent.</param>
    /// <param name="request">Ordered pending IDs, recipient name, contact details and reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completes when the pending links have been transferred.</returns>
    public Task HandoffAsync(string signerAccessCode, SignerHandoffRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FullName);
        AssignmentResource.ValidateTransfer(request.DocumentIds, request.Reason);
        if (string.IsNullOrWhiteSpace(request.Email) && string.IsNullOrWhiteSpace(request.WhatsAppPhoneNumber))
            throw new ValidationException("A recipient email or WhatsApp number is required.");
        return CallVoidAsync(WorkflowPath("handoff", signerAccessCode), HttpMethod.Post, request,
            cancellationToken, authenticate: false);
    }

    private static string WorkflowPath(string action, string signerAccessCode) =>
        AppendQueryString($"signers/{action}", AccessCodeQuery(RequireId(signerAccessCode, "Signer access code")));

    /// <summary><c>GET /signers/identity-verification?signer-access-code={code}</c> — get the current biometric verification state, backfilling a pending provider decision. Sends no workspace credential.</summary>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether capture can start, status, capture URL, expiration, and completion time. InReview permits signing but holds certification until approved.</returns>
    public Task<IdentityVerificationStatus> GetIdentityVerificationAsync(
        string signerAccessCode,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        return CallAsync<IdentityVerificationStatus>(
            AppendQueryString("signers/identity-verification", AccessCodeQuery(code)),
            HttpMethod.Get,
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>POST /signers/identity-verification?signer-access-code={code}</c> — record explicit biometric-processing consent and open a hosted capture session. Sends no workspace credential.</summary>
    /// <remarks>Only a missing or Expired session may be started. Pending, InReview, Approved, Declined, and Abandoned return 400. Restarting an Expired session adds no charge; Declined or Abandoned require a new document and assignment.</remarks>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="consent">The signer's explicit consent to biometric processing; must be true.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The session ID, capture URL, and optional expiration. Open the bearer URL as-is, including its fragment; never log or persist it.</returns>
    public Task<IdentityVerificationSession> StartIdentityVerificationAsync(
        string signerAccessCode,
        bool consent,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        if (!consent)
            throw new ValidationException("Explicit consent to biometric processing is required.");

        return CallAsync<IdentityVerificationSession>(
            AppendQueryString("signers/identity-verification", AccessCodeQuery(code)),
            HttpMethod.Post,
            new { consent },
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>GET /sign</c> — signer-facing endpoint: load the document and assignment data for the current signer access code.</summary>
    /// <remarks>
    /// Marks the document as viewed. The assignment carries only this signer's items. Returns 409 <c>DocumentNotReady</c>
    /// while the document is being prepared (retry with backoff) and 409 <c>DocumentClosed</c> once it was declined,
    /// cancelled, expired, or failed (do not retry). Gated signers get 400: <c>SignerDataUnconfirmed</c> or
    /// <c>TermsNotAccepted</c> for a digital-certificate signer, who must confirm data and accept terms first (the query
    /// flag is too late for that), and <c>EmailVerificationRequired</c>, <c>WhatsappVerificationRequired</c>, or
    /// <c>IdentityVerificationRequired</c> while the signer's code or identity check is pending. A closed access code
    /// returns only the ID, name, status, current signer, and certified-copy availability, with
    /// <see cref="DocumentDetails.IsSignerAccessClosed"/> true. The SDK does not retry.
    /// </remarks>
    /// <param name="signerAccessCode">The signer's access code identifying which assignment to load.</param>
    /// <param name="hasAcceptedTerms">When set, records whether the signer has accepted the terms of use; sent as the <c>has_accepted_terms</c> query flag.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document and assignment details available to the signer.</returns>
    public Task<DocumentDetails> GetAsync(
        string signerAccessCode,
        bool? hasAcceptedTerms = null,
        CancellationToken cancellationToken = default) =>
        GetWithOptionsAsync(signerAccessCode, new SigningDocumentParams { HasAcceptedTerms = hasAcceptedTerms }, cancellationToken);

    /// <summary><c>GET /sign</c> — load a signer's document with optional scroll requirement, envelope expansion or navigation.</summary>
    /// <remarks>
    /// Marks the document as viewed. The assignment carries only this signer's items. Returns 409 <c>DocumentNotReady</c>
    /// while the document is being prepared (retry with backoff) and 409 <c>DocumentClosed</c> once it was declined,
    /// cancelled, expired, or failed (do not retry). Gated signers get 400: <c>SignerDataUnconfirmed</c> or
    /// <c>TermsNotAccepted</c> for a digital-certificate signer, who must confirm data and accept terms first (the query
    /// flag is too late for that), and <c>EmailVerificationRequired</c>, <c>WhatsappVerificationRequired</c>, or
    /// <c>IdentityVerificationRequired</c> while the signer's code or identity check is pending. A closed access code
    /// returns only the ID, name, status, current signer, and certified-copy availability, with
    /// <see cref="DocumentDetails.IsSignerAccessClosed"/> true. The SDK does not retry.
    /// </remarks>
    /// <param name="signerAccessCode">Required signer credential; workspace credentials are never sent.</param>
    /// <param name="parameters">Terms flag, scroll and envelope expansions, and optional envelope document to open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document and the current signer's state.</returns>
    public Task<DocumentDetails> GetWithOptionsAsync(string signerAccessCode, SigningDocumentParams parameters, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var query = AccessCodeQuery(RequireId(signerAccessCode, "Signer access code"));
        if (parameters.HasAcceptedTerms.HasValue) query["has_accepted_terms"] = parameters.HasAcceptedTerms.Value ? "true" : "false";
        if (parameters.ExpandRequireScrollToEnd)
            query["expand"] = parameters.ExpandEnvelope ? "envelope,require_scroll_to_end" : "require_scroll_to_end";
        else if (parameters.ExpandEnvelope)
            query["expand"] = "envelope";
        if (parameters.DocumentId is not null) query["document_id"] = RequireId(parameters.DocumentId, "Document ID");
        return CallAsync<DocumentDetails>(AppendQueryString("sign", query), HttpMethod.Get,
            cancellationToken: cancellationToken, authenticate: false);
    }

    /// <summary><c>GET /signers/{signerId}/document?expand=envelope</c> — read the current document and its envelope before certificate or identity-check data confirmation.</summary>
    /// <param name="signerId">Signer whose current document to read.</param>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The document, current signer, and envelope summary.</returns>
    public Task<DocumentDetails> GetCurrentDocumentWithEnvelopeAsync(string signerId, string signerAccessCode, CancellationToken cancellationToken = default) =>
        CurrentDocumentAsync(signerId, signerAccessCode, expandEnvelope: true, cancellationToken);

    private Task<DocumentDetails> CurrentDocumentAsync(string signerId, string signerAccessCode, bool expandEnvelope, CancellationToken cancellationToken)
    {
        var signer = PathSegment(signerId, "Signer ID");
        var query = AccessCodeQuery(RequireId(signerAccessCode, "Signer access code"));
        if (expandEnvelope) query["expand"] = "envelope";
        return CallAsync<DocumentDetails>(AppendQueryString($"signers/{signer}/document", query),
            HttpMethod.Get, cancellationToken: cancellationToken, authenticate: false);
    }

    /// <summary><c>GET /sign/theme</c> — read the sender's branding before verification or after document deletion. Logo URLs require the signer access code.</summary>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The account name, colors, and optional logo URL.</returns>
    public Task<AccountTheme> GetThemeAsync(string signerAccessCode, CancellationToken cancellationToken = default) =>
        CallAsync<AccountTheme>(AppendQueryString("sign/theme", AccessCodeQuery(RequireId(signerAccessCode, "Signer access code"))),
            HttpMethod.Get, cancellationToken: cancellationToken, authenticate: false);

    /// <summary><c>GET /sign/logo</c> — download the sender's logo before verification or after document deletion.</summary>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The logo image bytes.</returns>
    public Task<byte[]> DownloadLogoAsync(string signerAccessCode, CancellationToken cancellationToken = default) =>
        CallBinaryAsync(AppendQueryString("sign/logo", AccessCodeQuery(RequireId(signerAccessCode, "Signer access code"))),
            HttpMethod.Get, cancellationToken, authenticate: false);

    /// <summary><c>POST /sign/certified-copy</c> — send a new 30-minute download link to the original signing contact. Works after signer access closes.</summary>
    /// <remarks>Email permits one resend per two minutes and ten per day; WhatsApp permits one resend per signature request. The SDK does not retry.</remarks>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="documentId">Optional other document in the code's envelope that this signer is on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Remaining availability and the masked destination.</returns>
    public Task<CertifiedCopyStatus> SendCertifiedCopyAsync(string signerAccessCode, string? documentId = null, CancellationToken cancellationToken = default)
    {
        if (documentId is not null) RequireId(documentId, "Document ID");
        return CallAsync<CertifiedCopyStatus>(AppendQueryString("sign/certified-copy", AccessCodeQuery(RequireId(signerAccessCode, "Signer access code"))),
            HttpMethod.Post, documentId is null ? null : new { document_id = documentId }, cancellationToken: cancellationToken, authenticate: false);
    }

    /// <summary><c>GET /signers/downloads/{token}</c> or <c>GET /signers/downloads/{token}/pades</c> — download a certified copy using its sent-link token. Expired or unknown tokens return 302, surfaced as an API exception; no redirect is followed.</summary>
    /// <param name="token">The 64 lowercase hexadecimal characters from a completion or resend link. Never log the token.</param>
    /// <param name="pades">Request the PAdES version; 404 when the document has none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The certified PDF bytes.</returns>
    public Task<byte[]> DownloadCertifiedCopyAsync(string token, bool pades = false, CancellationToken cancellationToken = default) =>
        CallBinaryAsync($"signers/downloads/{PathSegment(token, "Download token")}{(pades ? "/pades" : "")}",
            HttpMethod.Get, cancellationToken, authenticate: false);

    /// <summary><c>POST /signers/downloads/{token}/resend</c> — request a new certified-copy link from an expired link, subject to the same channel and resend limits. Copy receivers return 409.</summary>
    /// <param name="token">Known download-link token, including expired tokens.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Remaining availability and the masked destination.</returns>
    public Task<CertifiedCopyStatus> ResendCertifiedCopyAsync(string token, CancellationToken cancellationToken = default) =>
        CallAsync<CertifiedCopyStatus>($"signers/downloads/{PathSegment(token, "Download token")}/resend", HttpMethod.Post,
            cancellationToken: cancellationToken, authenticate: false);

    /// <summary><c>GET /signers/{signerId}/documents/{documentId}/download/original</c> — download an original document with its signer access code. Closed codes return 410; certified artifacts use sent-link tokens instead.</summary>
    /// <param name="signerId">Signer authorized by the access code.</param>
    /// <param name="documentId">Document reached by the access code.</param>
    /// <param name="signerAccessCode">Required signer credential.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The original document bytes.</returns>
    public Task<byte[]> DownloadOriginalAsync(string signerId, string documentId, string signerAccessCode, CancellationToken cancellationToken = default) =>
        DownloadArtifactAsync(signerId, documentId, DocumentArtifactNames.Original, RequireId(signerAccessCode, "Signer access code"), cancellationToken);

    /// <summary>Shared signer download call. Carries the access code when one is given and never the workspace credential.</summary>
    private Task<byte[]> DownloadArtifactAsync(string signerId, string documentId, string artifactName, string? accessCode, CancellationToken cancellationToken) =>
        CallBinaryAsync(AppendQueryString(
            $"signers/{PathSegment(signerId, "Signer ID")}/documents/{PathSegment(documentId, "Document ID")}/download/{PathSegment(artifactName, "Artifact name")}",
            accessCode is null ? null : AccessCodeQuery(accessCode)), HttpMethod.Get, cancellationToken, authenticate: false);

    /// <summary>
    /// <c>POST /documents/{documentId}/assignments/{assignmentId}?signer-access-code={code}</c>
    /// — sign by submitting the signer's item values. The body uses camelCase keys (<c>itemId</c>,
    /// <c>fieldId</c>, <c>pageId</c>, <c>value</c>), which <see cref="SignAssignmentValue"/> applies automatically.
    /// </summary>
    /// <remarks>
    /// For collect items, send the exact choice text, a checkbox boolean or a number. Omit the
    /// value for empty optional items. Required checkboxes must be true.
    /// Virtual assignments ignore the body, so pass an empty list, and return 400 unless the signer called
    /// <see cref="SignerResource.ConfirmDataAsync"/> first. Collect assignments return 400 unless the signer has
    /// both a signature and an initial image stored (<see cref="SignatureResource"/> upload), even when the document
    /// has no initial field. An item left out is filled when it can be (a read-only signature date; an optional one
    /// stays empty) and refused when the signer must give it. <c>DigitalCertificate</c> signers get 400 and sign through
    /// <see cref="StartCertificateAsync"/> and <see cref="CompleteCertificateAsync"/>. Signing again after signing
    /// returns 200 and changes nothing. Returns 409 <c>DocumentNotReady</c> while the document cannot be signed yet
    /// and 409 <c>DocumentClosed</c> once it closed (do not retry). The SDK does not retry.
    /// </remarks>
    /// <param name="documentId">Document containing the assignment.</param>
    /// <param name="assignmentId">Assignment whose field values are being submitted.</param>
    /// <param name="signerAccessCode">The signer's access code authorizing the submission.</param>
    /// <param name="values">Item values to submit, serialized with camelCase keys; an empty list for a virtual assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the assignment has been signed.</returns>
    public Task SignAsync(
        string documentId,
        string assignmentId,
        string signerAccessCode,
        IReadOnlyList<SignAssignmentValue> values,
        CancellationToken cancellationToken = default) =>
        SignWithScrollAsync(documentId, assignmentId, signerAccessCode, values, false, cancellationToken);

    /// <summary><c>POST /documents/{documentId}/assignments/{assignmentId}</c> — sign the document. Pass true only after the signer has scrolled to the end of every submitted document. False omits the declaration.</summary>
    public Task SignWithScrollAsync(
        string documentId,
        string assignmentId,
        string signerAccessCode,
        IReadOnlyList<SignAssignmentValue> values,
        bool scrolledToEnd,
        CancellationToken cancellationToken = default) =>
        CallVoidAsync(
            SignPath(documentId, assignmentId, signerAccessCode, values, scrolledToEnd),
            HttpMethod.Post,
            values,
            cancellationToken,
            authenticate: false);

    /// <summary><c>POST /documents/{documentId}/assignments/{assignmentId}</c> — sign the document and read the resulting assignment. Repeating it after signing changes nothing and returns the current assignment while the code is open.</summary>
    /// <param name="documentId">Document the assignment belongs to.</param>
    /// <param name="assignmentId">Assignment to sign.</param>
    /// <param name="signerAccessCode">The signer's access code. No workspace credential is sent.</param>
    /// <param name="values">Item values to submit; an empty list for a virtual assignment.</param>
    /// <param name="scrolledToEnd">Pass true only after the signer has scrolled to the end of the document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The assignment after signing, as this signer may see it.</returns>
    public Task<Assignment> SignWithResultAsync(
        string documentId,
        string assignmentId,
        string signerAccessCode,
        IReadOnlyList<SignAssignmentValue> values,
        bool scrolledToEnd = false,
        CancellationToken cancellationToken = default) =>
        CallAsync<Assignment>(
            SignPath(documentId, assignmentId, signerAccessCode, values, scrolledToEnd),
            HttpMethod.Post,
            values,
            cancellationToken,
            authenticate: false);

    private static string SignPath(string documentId, string assignmentId, string signerAccessCode,
        IReadOnlyList<SignAssignmentValue> values, bool scrolledToEnd)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentNullException.ThrowIfNull(values);
        return AppendQueryString($"documents/{document}/assignments/{assignment}", SigningQuery(code, scrolledToEnd));
    }

    /// <summary>
    /// <c>POST /signers/certificate/start?signer-access-code={code}</c> — start an
    /// ICP-Brasil digital-certificate signature and return the Web PKI token to sign.
    /// This route is required for assignments whose verification method is
    /// <c>DigitalCertificate</c>. It is not included in the published OpenAPI document.
    /// </summary>
    /// <param name="signerAccessCode">The signer's access code authorizing the signature.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The Web PKI token required to create the digital signature.</returns>
    public Task<CertificateStartResult> StartCertificateAsync(
        string signerAccessCode,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        var path = AppendQueryString("signers/certificate/start", AccessCodeQuery(code));

        return CallAsync<CertificateStartResult>(
            path,
            HttpMethod.Post,
            new Dictionary<string, object?> { [SignerAccessCodeParam] = code },
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary>
    /// <c>POST /signers/certificate/complete?signer-access-code={code}</c> — complete
    /// an ICP-Brasil digital-certificate signature using the signed Web PKI token returned by
    /// <see cref="StartCertificateAsync"/>. It is not included in the published OpenAPI document.
    /// </summary>
    /// <param name="signerAccessCode">The signer's access code authorizing the signature.</param>
    /// <param name="token">The Web PKI token returned by <see cref="StartCertificateAsync"/> after it has been signed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signer identity reported after the certificate signature is completed.</returns>
    public Task<CertificateCompleteResult> CompleteCertificateAsync(
        string signerAccessCode,
        string token,
        CancellationToken cancellationToken = default) =>
        CompleteCertificateWithScrollAsync(signerAccessCode, token, false, cancellationToken);

    /// <summary><c>POST /signers/certificate/complete</c> — complete the signed Web PKI token. Pass true only after the signer has scrolled to the end of every submitted document. False omits the declaration.</summary>
    public Task<CertificateCompleteResult> CompleteCertificateWithScrollAsync(
        string signerAccessCode,
        string token,
        bool scrolledToEnd,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        var signedToken = RequireId(token, "Certificate token");
        var path = AppendQueryString("signers/certificate/complete", SigningQuery(code, scrolledToEnd));

        return CallAsync<CertificateCompleteResult>(
            path,
            HttpMethod.Post,
            new Dictionary<string, object?>
            {
                [SignerAccessCodeParam] = code,
                ["token"] = signedToken,
            },
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>PUT /documents/{documentId}/assignments/{assignmentId}/reject?signer-access-code={code}</c> — signer-facing endpoint: decline an assignment with a reason.</summary>
    /// <param name="documentId">Document containing the assignment.</param>
    /// <param name="assignmentId">Assignment being declined.</param>
    /// <param name="signerAccessCode">The signer's access code authorizing the decline.</param>
    /// <param name="declineReason">Reason the signer is declining the assignment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the assignment has been declined.</returns>
    public Task DeclineAsync(
        string documentId,
        string assignmentId,
        string signerAccessCode,
        string declineReason,
        CancellationToken cancellationToken = default)
    {
        var document = PathSegment(documentId, "Document ID");
        var assignment = PathSegment(assignmentId, "Assignment ID");
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentException.ThrowIfNullOrWhiteSpace(declineReason);

        var path = AppendQueryString(
            $"documents/{document}/assignments/{assignment}/reject",
            AccessCodeQuery(code));

        return CallVoidAsync(
            path,
            HttpMethod.Put,
            new DeclineAssignmentRequest { DeclineReason = declineReason },
            cancellationToken,
            authenticate: false);
    }

    /// <summary><c>GET /signers/{signer_id}/document?signer-access-code={code}</c> — fetch the signer's current document.</summary>
    /// <param name="signerId">Signer whose current document to fetch.</param>
    /// <param name="signerAccessCode">The signer's access code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signer's current document details.</returns>
    public Task<DocumentDetails> GetCurrentDocumentAsync(
        string signerId,
        string signerAccessCode,
        CancellationToken cancellationToken = default) =>
        CurrentDocumentAsync(signerId, signerAccessCode, expandEnvelope: false, cancellationToken);

    /// <summary><c>GET /signers/{signer_id}/documents?signer-access-code={code}</c> — list the signer's documents whose signing step has been reached, authenticating with the signer access code only.</summary>
    /// <remarks>
    /// The signer must be the access code's own (otherwise 403); the code of an envelope document lists only that
    /// envelope's documents. Each assignment has no <c>signing_urls</c> and only the signer's own items; other signers
    /// and copy receivers come with <c>email</c>, <c>whatsapp_phone_number</c>, and <c>government_id</c> null and an
    /// empty <c>notification_history</c>.
    /// Workspace credentials are never sent. A null or blank access code is rejected rather than
    /// falling back to workspace access; use <see cref="ListDocumentsAsWorkspaceAsync"/> for that.
    /// Response <c>data</c>: an array of <see cref="DocumentListItem"/>, with <c>X-Pagination-*</c> headers in <see cref="PaginatedResult{T}.Meta"/>.
    /// </remarks>
    /// <param name="signerId">Signer whose documents to list.</param>
    /// <param name="signerAccessCode">Required. The signer's access code.</param>
    /// <param name="parameters">Optional filters by status, method, envelope, search text, sort and pagination. <c>Tags</c> requires <see cref="ListDocumentsAsWorkspaceAsync"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated collection of documents associated with the signer.</returns>
    public Task<PaginatedResult<DocumentListItem>> ListDocumentsAsync(
        string signerId,
        string signerAccessCode,
        SignerDocumentListParams? parameters = null,
        CancellationToken cancellationToken = default) =>
        SignerDocumentsAsync(signerId, "documents", RequireId(signerAccessCode, "Signer access code"), parameters, cancellationToken);

    /// <summary>
    /// <c>GET /signers/{signer_id}/documents</c> — list a signer's documents with the client's
    /// workspace credentials (API key or bearer token). The signer must belong to that workspace.
    /// No signer access code is sent.
    /// </summary>
    /// <remarks>Response <c>data</c>: an array of <see cref="DocumentListItem"/>, with <c>X-Pagination-*</c> headers in <see cref="PaginatedResult{T}.Meta"/>.</remarks>
    /// <param name="signerId">Signer whose documents to list.</param>
    /// <param name="parameters">Optional filters by tags, status, method, envelope, search text, sort and pagination (20 items by default, at most 50; a larger value answers 50).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated collection of documents associated with the signer.</returns>
    public Task<PaginatedResult<DocumentListItem>> ListDocumentsAsWorkspaceAsync(
        string signerId,
        SignerDocumentListParams? parameters = null,
        CancellationToken cancellationToken = default) =>
        SignerDocumentsAsync(signerId, "documents", null, parameters, cancellationToken);

    /// <summary>
    /// <c>GET /signers/{signer_id}/documents/search?signer-access-code={code}</c> — search the signer's
    /// documents by name, returning a compact representation. Use <see cref="ListDocumentsAsync"/> when you
    /// need the full document shape.
    /// </summary>
    /// <remarks>
    /// Workspace credentials are never sent. A null or blank access code is rejected rather than
    /// falling back to workspace access; use <see cref="SearchDocumentsAsWorkspaceAsync"/> for that.
    /// </remarks>
    /// <param name="signerId">Signer whose documents to search.</param>
    /// <param name="signerAccessCode">Required. The signer's access code.</param>
    /// <param name="parameters">Optional filters by status, method, envelope, search text, sort and pagination. <c>Tags</c> requires <see cref="SearchDocumentsAsWorkspaceAsync"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated collection of documents matching the search.</returns>
    public Task<PaginatedResult<DocumentListItem>> SearchDocumentsAsync(
        string signerId,
        string signerAccessCode,
        SignerDocumentListParams? parameters = null,
        CancellationToken cancellationToken = default) =>
        SignerDocumentsAsync(signerId, "documents/search", RequireId(signerAccessCode, "Signer access code"), parameters, cancellationToken);

    /// <summary>
    /// <c>GET /signers/{signer_id}/documents/search</c> — search a signer's documents with the client's
    /// workspace credentials (API key or bearer token). The signer must belong to that workspace.
    /// No signer access code is sent.
    /// </summary>
    /// <remarks>Response <c>data</c>: an array of compact <see cref="DocumentListItem"/> entries.</remarks>
    /// <param name="signerId">Signer whose documents to search.</param>
    /// <param name="parameters">Optional filters by tags, status, method, envelope, search text, sort and pagination.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated collection of documents matching the search.</returns>
    public Task<PaginatedResult<DocumentListItem>> SearchDocumentsAsWorkspaceAsync(
        string signerId,
        SignerDocumentListParams? parameters = null,
        CancellationToken cancellationToken = default) =>
        SignerDocumentsAsync(signerId, "documents/search", null, parameters, cancellationToken);

    /// <summary>
    /// Shared signer-document list/search call. With an access code the request carries only that
    /// code; without one it carries the workspace credential. Public callers decide which explicitly.
    /// </summary>
    private Task<PaginatedResult<DocumentListItem>> SignerDocumentsAsync(
        string signerId,
        string route,
        string? accessCode,
        SignerDocumentListParams? parameters,
        CancellationToken cancellationToken)
    {
        var signer = PathSegment(signerId, "Signer ID");
        var query = BuildDocumentQuery(parameters);
        if (accessCode is not null && query.ContainsKey("tags"))
            throw new ValidationException("Tag filters require the AsWorkspaceAsync methods.");
        if (accessCode is not null)
            query[SignerAccessCodeParam] = accessCode;

        return CallListAsync<DocumentListItem>(
            $"signers/{signer}/{route}",
            query,
            cancellationToken,
            authenticate: accessCode is null);
    }

    /// <summary><c>PUT /signers/documents/sign-multiple?signer-access-code={code}</c> — sign multiple virtual-method documents in one request.</summary>
    /// <param name="signerAccessCode">The signer's access code authorizing the signatures.</param>
    /// <param name="documentIds">Documents to sign; must contain at least one id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when all requested documents have been signed.</returns>
    public Task SignMultipleAsync(
        string signerAccessCode,
        IReadOnlyList<string> documentIds,
        CancellationToken cancellationToken = default) =>
        SignMultipleWithScrollAsync(signerAccessCode, documentIds, false, cancellationToken);

    /// <summary><c>PUT /signers/documents/sign-multiple</c> — sign multiple virtual documents. Pass true only after the signer has scrolled to the end of every submitted document. False omits the declaration.</summary>
    public Task SignMultipleWithScrollAsync(
        string signerAccessCode,
        IReadOnlyList<string> documentIds,
        bool scrolledToEnd,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentNullException.ThrowIfNull(documentIds);
        if (documentIds.Count == 0)
            throw new ValidationException("At least one document ID is required.");

        var path = AppendQueryString(
            "signers/documents/sign-multiple",
            SigningQuery(code, scrolledToEnd));

        return CallVoidAsync(
            path,
            HttpMethod.Put,
            new SignMultipleDocumentsRequest { DocumentIds = documentIds },
            cancellationToken,
            authenticate: false);
    }

    /// <summary><c>PUT /signers/documents/decline-multiple?signer-access-code={code}</c> — decline multiple documents at once with a single reason.</summary>
    /// <param name="signerAccessCode">The signer's access code authorizing the declines.</param>
    /// <param name="documentIds">Documents to decline; must contain at least one id.</param>
    /// <param name="declineReason">Reason applied to every declined document.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when all requested documents have been declined.</returns>
    public Task DeclineMultipleAsync(
        string signerAccessCode,
        IReadOnlyList<string> documentIds,
        string declineReason,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentNullException.ThrowIfNull(documentIds);
        if (documentIds.Count == 0)
            throw new ValidationException("At least one document ID is required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(declineReason);

        var path = AppendQueryString(
            "signers/documents/decline-multiple",
            AccessCodeQuery(code));

        return CallVoidAsync(
            path,
            HttpMethod.Put,
            new DeclineMultipleDocumentsRequest
            {
                DocumentIds = documentIds,
                DeclineReason = declineReason,
            },
            cancellationToken,
            authenticate: false);
    }

    /// <summary><c>GET /signers/{signer_id}/documents/{document_id}/download/{artifact_name}</c> — legacy link without a signer code. The API answers 302 to the expired-link page, surfaced as an API exception, and the route serves only <c>original</c>. Use <see cref="DownloadOriginalAsync"/> or <see cref="DownloadCertifiedCopyAsync"/>.</summary>
    /// <param name="signerId">Signer requesting the download.</param>
    /// <param name="documentId">Document to download.</param>
    /// <param name="artifactName">Which artifact to download; one of the <see cref="DocumentArtifactNames"/> values (<c>original</c>, <c>certificated</c>, <c>certificate-page</c>, <c>pades</c>, <c>bundle</c>). Defaults to <c>certificated</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw document artifact bytes.</returns>
    [Obsolete("The API answers 302 without a signer access code. Use DownloadOriginalAsync with a signer access code, or DownloadCertifiedCopyAsync with a sent-link token.")]
    public Task<byte[]> DownloadPublicAsync(
        string signerId,
        string documentId,
        string artifactName = DocumentArtifactNames.Certificated,
        CancellationToken cancellationToken = default) =>
        DownloadArtifactAsync(signerId, documentId, artifactName, null, cancellationToken);

    /// <summary>Legacy download overload. A supplied signer code authorizes only the original artifact; without a code, production returns a 302 expired-link response. Use DownloadOriginalAsync or DownloadCertifiedCopyAsync.</summary>
    /// <param name="signerId">Signer requesting the download.</param>
    /// <param name="documentId">Document to download.</param>
    /// <param name="signerAccessCode">Signer credential for an original artifact; null retains the legacy unauthenticated request.</param>
    /// <param name="artifactName">Which artifact to download; one of the <see cref="DocumentArtifactNames"/> values (<c>original</c>, <c>certificated</c>, <c>certificate-page</c>, <c>pades</c>, <c>bundle</c>). Defaults to <c>certificated</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw document artifact bytes.</returns>
    [Obsolete("Use DownloadOriginalAsync with a signer access code, or DownloadCertifiedCopyAsync with a sent-link token.")]
    public Task<byte[]> DownloadAsync(
        string signerId,
        string documentId,
        string? signerAccessCode = null,
        string artifactName = DocumentArtifactNames.Certificated,
        CancellationToken cancellationToken = default) =>
        DownloadArtifactAsync(signerId, documentId, artifactName,
            signerAccessCode is null ? null : RequireId(signerAccessCode, "Signer access code"), cancellationToken);

    /// <summary>
    /// Build the shared signer-document query. Both the list and search routes accept the same keys;
    /// each documents a different subset and ignores the rest, so only values the caller set are sent.
    /// </summary>
    private static Dictionary<string, string?> BuildDocumentQuery(SignerDocumentListParams? parameters)
    {
        var query = new Dictionary<string, string?>();
        if (parameters is null) return query;

        if (parameters.EnvelopeId is not null) query["envelope_id"] = RequireId(parameters.EnvelopeId, "Envelope ID");
        if (!string.IsNullOrWhiteSpace(parameters.Search)) query["search"] = parameters.Search;
        if (!string.IsNullOrWhiteSpace(parameters.Status)) query["status"] = parameters.Status;
        if (!string.IsNullOrWhiteSpace(parameters.Method)) query["method"] = parameters.Method;
        if (!string.IsNullOrWhiteSpace(parameters.Tags)) query["tags"] = parameters.Tags;
        if (!string.IsNullOrWhiteSpace(parameters.Sort)) query["sort"] = parameters.Sort;
        if (parameters.Page.HasValue) query["page"] = parameters.Page.Value.ToString();
        if (parameters.PerPage.HasValue) query["per-page"] = parameters.PerPage.Value.ToString();

        return query;
    }

    private static Dictionary<string, string?> SigningQuery(string code, bool scrolledToEnd)
    {
        var query = AccessCodeQuery(code);
        if (scrolledToEnd) query["scrolled_to_end"] = "true";
        return query;
    }
}
