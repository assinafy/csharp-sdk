using System.Text.Json;
using System.Text.RegularExpressions;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;

namespace Assinafy.Sdk.Resources;

/// <summary>Account-scoped signer management and signer self-service endpoints.</summary>
public sealed partial class SignerResource : BaseResource
{
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex EmailRegex();

    internal SignerResource(HttpClient http, string? defaultAccountId = null, Action<HttpRequestMessage>? authenticate = null)
        : base(http, defaultAccountId, authenticate) { }

    /// <summary><c>POST /accounts/{account_id}/signers</c> — create a signer within the workspace.</summary>
    /// <remarks>An undeliverable e-mail returns 400 <c>InvalidEmail</c>; an e-mail already used by another contact of the workspace returns 400.</remarks>
    /// <param name="request">New signer details; <c>FullName</c> is required and, when present, <c>Email</c> must be a valid address.</param>
    /// <param name="accountId">Workspace account to create the signer in; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newly created signer.</returns>
    public Task<Signer> CreateAsync(
        CreateSignerRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FullName);
        AssertOptionalEmail(request.Email);

        var id = AccountId(accountId);
        return CallAsync<Signer>(
            $"accounts/{id}/signers",
            HttpMethod.Post,
            request,
            cancellationToken: cancellationToken,
            idempotencyKey: request.IdempotencyKey);
    }

    /// <summary><c>GET /accounts/{account_id}/signers/{signer_id}</c> — fetch a single signer's profile.</summary>
    /// <param name="signerId">Signer to fetch.</param>
    /// <param name="accountId">Workspace account that owns the signer; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested signer.</returns>
    public Task<Signer> GetAsync(
        string signerId,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        var signer = PathSegment(signerId, "Signer ID");
        return CallAsync<Signer>($"accounts/{id}/signers/{signer}", HttpMethod.Get,
            cancellationToken: cancellationToken);
    }

    /// <summary><c>GET /accounts/{account_id}/signers</c> — list signers with optional <c>search</c>, <c>page</c>, and <c>per-page</c> filters.</summary>
    /// <param name="queryParams">Optional filters: <c>search</c> (partial name or email match), <c>sort</c> (<c>full_name</c> or <c>updated_at</c>, prefixed with <c>-</c> for descending), <c>page</c> (1-based), and <c>per-page</c> (page size).</param>
    /// <param name="accountId">Workspace account whose signers to list; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A paginated collection of signers.</returns>
    public Task<PaginatedResult<Signer>> ListAsync(
        IDictionary<string, string?>? queryParams = null,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        return CallListAsync<Signer>($"accounts/{id}/signers", queryParams, cancellationToken);
    }

    /// <summary><c>PUT /accounts/{account_id}/signers/{signer_id}</c> — update a signer. Verification integrity rules may block changing email or WhatsApp phone for in-flight signers.</summary>
    /// <remarks>An undeliverable new e-mail returns 400 <c>InvalidEmail</c>; an e-mail already used by another contact of the workspace returns 400.</remarks>
    /// <param name="signerId">Signer to update.</param>
    /// <param name="request">Fields to update; when present, <c>Email</c> must be a valid address.</param>
    /// <param name="accountId">Workspace account that owns the signer; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated signer.</returns>
    public Task<Signer> UpdateAsync(
        string signerId,
        UpdateSignerRequest request,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        AssertOptionalEmail(request.Email);

        if (request.CancelPreviousLinks == true && (request.ClearEmail || request.ClearWhatsAppPhoneNumber))
            throw new ValidationException("Previous links can be cancelled only when replacing an address, not clearing one.");

        var body = JsonSerializer.SerializeToNode(request, JsonOptions)!.AsObject();
        Clear("email", request.ClearEmail);
        Clear("government_id", request.ClearGovernmentId);
        Clear("whatsapp_phone_number", request.ClearWhatsAppPhoneNumber);

        var id = AccountId(accountId);
        var signer = PathSegment(signerId, "Signer ID");
        return CallAsync<Signer>(
            $"accounts/{id}/signers/{signer}",
            HttpMethod.Put,
            body,
            cancellationToken: cancellationToken);

        void Clear(string attribute, bool clear)
        {
            if (clear && !body.TryAdd(attribute, null))
                throw new ValidationException($"{attribute} cannot be both set and cleared.");
        }
    }

    /// <summary><c>DELETE /accounts/{account_id}/signers/{signer_id}</c> — remove a signer from the workspace.</summary>
    /// <param name="signerId">Signer to remove.</param>
    /// <param name="accountId">Workspace account that owns the signer; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the signer has been removed.</returns>
    public Task DeleteAsync(
        string signerId,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        var id = AccountId(accountId);
        var signer = PathSegment(signerId, "Signer ID");
        return CallVoidAsync($"accounts/{id}/signers/{signer}", HttpMethod.Delete,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Convenience helper: page through <see cref="ListAsync"/> filtered by the email
    /// (a server-side fuzzy <c>search</c>, 50 per page, the API maximum) and return the first exact, case-insensitive
    /// email match across all result pages, or <see langword="null"/> if none exists.
    /// </summary>
    /// <param name="email">Exact email address to match (case-insensitive); also used as the server-side search term.</param>
    /// <param name="accountId">Workspace account to search; falls back to the client default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching signer, or <see langword="null"/> if none exists.</returns>
    public async Task<Signer?> FindByEmailAsync(
        string email,
        string? accountId = null,
        CancellationToken cancellationToken = default)
    {
        AssertEmail(email);
        var id = AccountId(accountId);

        var page = 1;
        var seenPages = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var result = await CallListAsync<Signer>(
                $"accounts/{id}/signers",
                new Dictionary<string, string?>
                {
                    ["search"] = email,
                    ["per-page"] = "50",
                    ["page"] = page.ToString(),
                },
                cancellationToken).ConfigureAwait(false);

            var match = result.Data.FirstOrDefault(s =>
                string.Equals(s.Email, email, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;

            var pageFingerprint = string.Join(
                '\n',
                result.Data.Select(signer => $"{signer.Id}\t{signer.Email}"));
            long? lastPage = result.Meta?.LastPage;
            if (lastPage is null && result.Meta is { Total: int total, PerPage: > 0 } meta)
                lastPage = ((long)total + meta.PerPage!.Value - 1) / meta.PerPage.Value;

            if (result.Data.Count == 0 ||
                !seenPages.Add(pageFingerprint) ||
                lastPage is not null && page >= lastPage)
                return null;

            page++;
        }
    }

    /// <summary><c>GET /signers/self</c> — signer-facing endpoint: load the signer's own profile using only an access code.</summary>
    /// <param name="signerAccessCode">The signer's per-assignment access code (issued with the signing link) that authorizes this self-service call.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signer's profile and current signing-state flags.</returns>
    public Task<Signer> GetSelfAsync(
        string signerAccessCode,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        var path = AppendQueryString("signers/self", AccessCodeQuery(code));

        return CallAsync<Signer>(
            path,
            HttpMethod.Get,
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>PUT /signers/accept-terms</c> — record acceptance of the terms and return the signer name, email, and acceptance flag.</summary>
    /// <param name="signerAccessCode">The signer's per-assignment access code (issued with the signing link) that authorizes this self-service call.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signer name, email, and recorded terms acceptance. This route returns no signer ID.</returns>
    public Task<Signer> AcceptTermsAsync(
        string signerAccessCode,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        var path = AppendQueryString("signers/accept-terms", AccessCodeQuery(code));

        return CallAsync<Signer>(
            path,
            HttpMethod.Put,
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>PUT /signers/language?signer-access-code={code}</c> — save the signing page and message language before or after verification. Regional variants such as en-US normalize to en.</summary>
    public Task<SignerLanguage> SetLanguageAsync(string signerAccessCode, string language, CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        return CallAsync<SignerLanguage>(AppendQueryString("signers/language", AccessCodeQuery(code)), HttpMethod.Put,
            new { language }, cancellationToken, authenticate: false);
    }

    /// <summary><c>PUT /signers/stop-reminders?signer-access-code={code}</c> — stop automatic reminders for this signature request or its whole envelope. Manual reminders and deadline notices continue.</summary>
    /// <param name="signerAccessCode">The signer access code carried by an automatic reminder link.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when automatic reminders have been stopped.</returns>
    public Task StopRemindersAsync(
        string signerAccessCode,
        CancellationToken cancellationToken = default)
    {
        var code = RequireId(signerAccessCode, "Signer access code");
        var path = AppendQueryString("signers/stop-reminders", AccessCodeQuery(code));

        return CallVoidAsync(
            path,
            HttpMethod.Put,
            cancellationToken: cancellationToken,
            authenticate: false);
    }

    /// <summary><c>POST /verify</c> — verify an email or WhatsApp one-time code. The API returns no data, and answers 409 when the signer was replaced or their contact changed meanwhile, so the code no longer counts.</summary>
    /// <param name="signerAccessCode">The signer's per-assignment access code (issued with the signing link) that authorizes this self-service call.</param>
    /// <param name="verificationCode">The one-time verification code delivered to the signer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the one-time code has been verified.</returns>
    public Task VerifyAsync(
        string signerAccessCode,
        string verificationCode,
        CancellationToken cancellationToken = default)
    {
        var accessCode = RequireId(signerAccessCode, "Signer access code");
        var code = RequireId(verificationCode, "Verification code");
        var path = AppendQueryString("verify", AccessCodeQuery(accessCode));

        return CallVoidAsync(
            path,
            HttpMethod.Post,
            new Dictionary<string, object?> { ["verification-code"] = code },
            cancellationToken,
            authenticate: false);
    }

    /// <summary><c>POST /verify</c> — verify an emailed OTP. The API returns no data; the returned <see cref="VerifyEmailResult"/> is a synthetic legacy result.</summary>
    /// <param name="signerAccessCode">The signer's per-assignment access code (issued with the signing link) that authorizes this self-service call.</param>
    /// <param name="verificationCode">The one-time code that was emailed to the signer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A compatibility result reporting successful verification. The current operation returns no data.</returns>
    [Obsolete("Use VerifyAsync. The API returns no data, so this result is not read from the response.")]
    public async Task<VerifyEmailResult> VerifyEmailAsync(
        string signerAccessCode,
        string verificationCode,
        CancellationToken cancellationToken = default)
    {
        await VerifyAsync(signerAccessCode, verificationCode, cancellationToken).ConfigureAwait(false);

        return new VerifyEmailResult
        {
            IsEmailVerified = true,
        };
    }

    /// <summary>
    /// <c>PUT /documents/{document_id}/signers/confirm-data</c> — signer-facing endpoint:
    /// confirm the signer's email or WhatsApp number and optionally record terms acceptance.
    /// Virtual assignments require this call to succeed before <see cref="SigningResource.SignAsync"/>.
    /// Only <c>email</c>, <c>whatsapp_phone_number</c>, and <c>has_accepted_terms</c> are sent. Set the name and
    /// CPF/CNPJ with <see cref="UpdateAsync"/> before creating the assignment.
    /// </summary>
    /// <param name="documentId">Document the signer is party to.</param>
    /// <param name="signerAccessCode">The signer's per-assignment access code (issued with the signing link) that authorizes this self-service call.</param>
    /// <param name="request">Contact details required by the signer's verification or notification channel, and optional terms acceptance. Existing contact details must match the signer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes after the signer data is confirmed. Use <see cref="ConfirmDataWithResultAsync"/> to receive the updated signer payload.</returns>
    public Task ConfirmDataAsync(
        string documentId,
        string signerAccessCode,
        ConfirmSignerDataRequest request,
        CancellationToken cancellationToken = default)
    {
        var document = PathSegment(documentId, "Document ID");
        var code = RequireId(signerAccessCode, "Signer access code");
        ArgumentNullException.ThrowIfNull(request);
        AssertOptionalEmail(request.Email);

        var body = new Dictionary<string, object?>();
        if (request.Email is not null) body["email"] = request.Email;
        if (request.WhatsAppPhoneNumber is not null) body["whatsapp_phone_number"] = request.WhatsAppPhoneNumber;
        if (request.HasAcceptedTerms.HasValue) body["has_accepted_terms"] = request.HasAcceptedTerms.Value;

        return CallVoidAsync(AppendQueryString($"documents/{document}/signers/confirm-data", AccessCodeQuery(code)),
            HttpMethod.Put, body, cancellationToken, authenticate: false);
    }

    /// <summary><c>PUT /documents/{document_id}/signers/confirm-data</c>, then <c>GET /signers/self</c> — confirm data and fetch the updated signer. Confirmation itself returns no signer payload.</summary>
    /// <param name="documentId">Document the signer is party to.</param>
    /// <param name="signerAccessCode">Required signer access code.</param>
    /// <param name="request">Contact values and terms acceptance to confirm.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signer fetched after successful confirmation. A read failure does not undo confirmation.</returns>
    public async Task<Signer> ConfirmDataWithResultAsync(
        string documentId,
        string signerAccessCode,
        ConfirmSignerDataRequest request,
        CancellationToken cancellationToken = default)
    {
        await ConfirmDataAsync(documentId, signerAccessCode, request, cancellationToken).ConfigureAwait(false);
        return await GetSelfAsync(signerAccessCode, cancellationToken).ConfigureAwait(false);
    }

    private static void AssertOptionalEmail(string? email)
    {
        if (email is not null)
            AssertEmail(email);
    }

    private static void AssertEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !EmailRegex().IsMatch(email))
            throw new ValidationException("Invalid email address.");
    }
}
