using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Authentication;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Support;

namespace Assinafy.Sdk;

/// <summary>
/// Top-level entry point for the Assinafy API. It is thread-safe and holds a pooled
/// <see cref="HttpClient"/>; create one and reuse it for the lifetime of your application,
/// or register it as a singleton in your container.
/// </summary>
public sealed class AssinafyClient : IDisposable
{
    private static readonly string SdkVersion =
        typeof(AssinafyClient).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;

    internal bool OwnsHttpClient => _ownsHttpClient;

    /// <summary>
    /// OAuth 2.1 authorization-code flow with PKCE, for applications acting in another user's
    /// workspace with that user's permission. Automating your own workspace needs an API key instead.
    /// </summary>
    public OAuthResource OAuth { get; }

    /// <summary>Workspace account management: account CRUD, theme, logo, and document KPIs.</summary>
    public AccountResource Accounts { get; }

    /// <summary>Workspace teams, membership and credential visibility.</summary>
    public TeamResource Teams { get; }

    /// <summary>Authenticated-user profile, notification preferences, and cross-account document KPIs.</summary>
    public UserResource Users { get; }

    /// <summary>Document upload, lookup, download, activities, and verification.</summary>
    public DocumentResource Documents { get; }

    /// <summary>Multi-document envelopes, cost estimates, activities, and ZIP downloads.</summary>
    public EnvelopeResource Envelopes { get; }

    /// <summary>Schedule assignments and envelopes, list pending sends, cancel or send them now.</summary>
    public ScheduledSendResource ScheduledSends { get; }

    /// <summary>Allowed iframe origins and short-lived embedded signing sessions.</summary>
    public EmbedResource Embed { get; }

    /// <summary>Contract terms, amendments, renewals, termination, and workspace contract tracking.</summary>
    public ContractResource Contracts { get; }

    /// <summary>Account-scoped signer management and signer self-service endpoints.</summary>
    public SignerResource Signers { get; }

    /// <summary>Signature assignment creation, cost estimation, resend, expiration, and identity reviews.</summary>
    public AssignmentResource Assignments { get; }

    /// <summary>Template upload, listing, update, deletion, details, and page downloads.</summary>
    public TemplateResource Templates { get; }

    /// <summary>Workspace tag management and document tag attachment.</summary>
    public TagResource Tags { get; }

    /// <summary>Field definition CRUD and value validation.</summary>
    public FieldResource Fields { get; }

    /// <summary>Public document lookup and signer token delivery.</summary>
    public PublicDocumentResource PublicDocuments { get; }

    /// <summary>Signer-facing document access, signing, declining, certificate signing, biometric capture, and public downloads.</summary>
    public SigningResource Signing { get; }

    /// <summary>Signer signature/initial image upload and download.</summary>
    public SignatureResource Signatures { get; }

    /// <summary>Webhook subscription configuration, event catalog, and dispatch history.</summary>
    public WebhookResource Webhooks { get; }

    /// <summary>Create a client with an internally owned <see cref="HttpClient"/>.</summary>
    /// <param name="options">Authentication, account, base URL, and timeout configuration.</param>
    public AssinafyClient(AssinafyClientOptions options)
        : this(options, new HttpClient(CreatePrimaryHandler()), ownsHttpClient: true) { }

    /// <summary>
    /// Create a client backed by a caller-supplied <see cref="HttpClient"/>.
    /// The caller is responsible for the lifetime of <paramref name="http"/>;
    /// this constructor will not dispose it. Use this overload to register the client with
    /// <c>IHttpClientFactory</c> in an ASP.NET Core container.
    /// Requests reject <c>Authorization</c>, <c>X-Api-Key</c>, <c>Cookie</c> and <c>Idempotency-Key</c> default headers;
    /// configure credentials with <see cref="AssinafyClientOptions"/> instead.
    /// Authentication is attached per request, so the supplied client's default
    /// headers are not mutated with credentials. Its <see cref="HttpClient.BaseAddress"/>
    /// must match <see cref="AssinafyClientOptions.BaseUrl"/>. When using an API key,
    /// configure the supplied primary handler with automatic redirects disabled —
    /// <see cref="CreatePrimaryHandler"/> does this — because .NET otherwise forwards
    /// custom headers such as <c>X-Api-Key</c> to redirect targets. Make OAuth token and revoke
    /// calls through a client created without an <see cref="HttpClient"/> instead, whose transport
    /// no retry or hedging handler can reach.
    /// </summary>
    /// <param name="options">Authentication, account, and base URL configuration. Its timeout is ignored for a supplied client.</param>
    /// <param name="http">Caller-owned HTTP client whose existing base address, if set, matches <paramref name="options"/>.</param>
    public AssinafyClient(AssinafyClientOptions options, HttpClient http)
        : this(options, http ?? throw new ArgumentNullException(nameof(http)), ownsHttpClient: false) { }

    internal AssinafyClient(AssinafyClientOptions options, HttpClient http, bool ownsHttpClient)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _ownsHttpClient = ownsHttpClient;

        try
        {
            ArgumentNullException.ThrowIfNull(options);

            if (!string.IsNullOrWhiteSpace(options.ApiKey) && !string.IsNullOrWhiteSpace(options.Token))
                throw new ValidationException(
                    "ApiKey and Token are mutually exclusive; provide exactly one (or neither for public-only access).");

            var authenticate = BuildAuthenticator(options);
            ConfigureHttpClient(_http, options, applyTimeout: ownsHttpClient);
            OAuth = new OAuthResource(_http, authenticate);
            Accounts = new AccountResource(_http, options.AccountId, authenticate);
            Teams = new TeamResource(_http, options.AccountId, authenticate);
            Users = new UserResource(_http, authenticate);
            Documents = new DocumentResource(_http, options.AccountId, authenticate);
            Envelopes = new EnvelopeResource(_http, options.AccountId, authenticate);
            ScheduledSends = new ScheduledSendResource(_http, options.AccountId, authenticate);
            Embed = new EmbedResource(_http, options.AccountId, authenticate);
            Contracts = new ContractResource(_http, options.AccountId, authenticate);
            Signers = new SignerResource(_http, options.AccountId, authenticate);
            Assignments = new AssignmentResource(_http, options.AccountId, authenticate);
            Templates = new TemplateResource(_http, options.AccountId, authenticate);
            Tags = new TagResource(_http, options.AccountId, authenticate);
            Fields = new FieldResource(_http, options.AccountId, authenticate);
            PublicDocuments = new PublicDocumentResource(_http, authenticate);
            Signing = new SigningResource(_http, authenticate);
            Signatures = new SignatureResource(_http, authenticate);
            Webhooks = new WebhookResource(_http, options.AccountId, authenticate);
        }
        catch
        {
            if (_ownsHttpClient)
                _http.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Build the per-request authentication step. Auth is applied to each outgoing
    /// <see cref="HttpRequestMessage"/> rather than to the <see cref="HttpClient"/>'s shared
    /// default headers, so a caller-supplied client is never mutated and is safe to reuse.
    /// </summary>
    private static Action<HttpRequestMessage>? BuildAuthenticator(AssinafyClientOptions options)
    {
        if (!string.IsNullOrEmpty(options.ApiKey))
        {
            var apiKey = options.ApiKey;
            if (!HeaderValue.IsSafe(apiKey))
                throw new ValidationException("ApiKey must be visible ASCII characters without whitespace.");

            return request => request.Headers.Add("X-Api-Key", apiKey);
        }

        if (!string.IsNullOrEmpty(options.Token))
        {
            var token = options.Token;
            var paddingIndex = token.IndexOf('=');
            var tokenBody = paddingIndex < 0 ? token : token[..paddingIndex];
            if (tokenBody.Length == 0 ||
                tokenBody.Any(character =>
                    !char.IsAsciiLetterOrDigit(character) &&
                    character is not ('-' or '.' or '_' or '~' or '+' or '/')) ||
                paddingIndex >= 0 && token.Skip(paddingIndex).Any(character => character != '='))
                throw new ValidationException("Token is not a valid Bearer credential.");

            AuthenticationHeaderValue authorization;
            try
            {
                authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            catch (FormatException ex)
            {
                throw new ValidationException("Token is not a valid Bearer credential.", null, ex);
            }

            return request => request.Headers.Authorization = authorization;
        }

        return null;
    }

    private static void ConfigureHttpClient(HttpClient http, AssinafyClientOptions options, bool applyTimeout)
    {
        var configuredBaseUrl = (string.IsNullOrWhiteSpace(options.BaseUrl)
            ? AssinafyClientOptions.DefaultBaseUrl
            : options.BaseUrl).Trim();
        var baseAddress = ValidateBaseAddress(configuredBaseUrl);

        // Uri equality ignores user info and fragment, so compare the complete serialized form.
        if (http.BaseAddress is not null && http.BaseAddress.AbsoluteUri != baseAddress.AbsoluteUri)
            throw new ValidationException(
                "The supplied HttpClient BaseAddress must match AssinafyClientOptions.BaseUrl.");

        try
        {
            http.BaseAddress ??= baseAddress;
        }
        catch (InvalidOperationException ex)
        {
            throw new ValidationException(
                "The supplied HttpClient has already sent a request and has no BaseAddress. " +
                "Set its BaseAddress to AssinafyClientOptions.BaseUrl before first use.", null, ex);
        }

        if (applyTimeout)
        {
            if (options.Timeout <= TimeSpan.Zero && options.Timeout != Timeout.InfiniteTimeSpan)
                throw new ValidationException("Timeout must be greater than zero or infinite.");

            http.Timeout = options.Timeout;
        }

        var headers = http.DefaultRequestHeaders;
        if (!headers.Accept.Any(a => string.Equals(a.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)))
            headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (!headers.UserAgent.Any(h => h.Product?.Name == "assinafy-csharp-sdk"))
            headers.UserAgent.Add(new ProductInfoHeaderValue("assinafy-csharp-sdk", SdkVersion));
    }

    /// <summary>
    /// Create the primary handler the SDK uses for its own transport: automatic redirects disabled
    /// (so <c>X-Api-Key</c> is never forwarded to a redirect target), cookies disabled
    /// (so sessions cannot bleed between workspace and signer requests), a five-minute pooled
    /// connection lifetime (so a long-lived client still picks up DNS changes), and TLS 1.2 or
    /// 1.3 only (TLS 1.0 and 1.1 are refused).
    /// </summary>
    /// <remarks>
    /// Pass this to <c>ConfigurePrimaryHttpMessageHandler</c> when registering the client with
    /// <c>IHttpClientFactory</c>, or use it directly when constructing your own
    /// <see cref="HttpClient"/> for the <see cref="AssinafyClient(AssinafyClientOptions, HttpClient)"/>
    /// overload, to get the same protections as an SDK-owned transport.
    /// </remarks>
    /// <returns>A handler configured for safe credential handling on a long-lived client.</returns>
    public static SocketsHttpHandler CreatePrimaryHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        SslOptions = new SslClientAuthenticationOptions
        {
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        },
    };

    private static Uri ValidateBaseAddress(string value)
    {
        if (!Uri.TryCreate(value.TrimEnd('/') + "/", UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/v1/")
            throw new ValidationException(
                "BaseUrl must be an absolute HTTPS URL whose path is exactly /v1 and has no user info, query, or fragment.");

        return uri;
    }

    /// <summary>Convenience factory that creates an API-key client and optionally tweaks options.</summary>
    /// <param name="apiKey">API key sent in the <c>X-Api-Key</c> header.</param>
    /// <param name="accountId">Default workspace account ID for account-scoped resources.</param>
    /// <param name="configure">Optional callback that can change the generated client options.</param>
    /// <returns>A configured Assinafy client.</returns>
    public static AssinafyClient Create(
        string apiKey,
        string accountId,
        Action<AssinafyClientOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        var options = new AssinafyClientOptions { ApiKey = apiKey, AccountId = accountId };
        configure?.Invoke(options);
        return new AssinafyClient(options);
    }

    /// <summary>
    /// Build a client from a dictionary of configuration keys. Accepts both
    /// snake_case (<c>api_key</c>, <c>account_id</c>) and camelCase (<c>apiKey</c>,
    /// <c>accountId</c>) variants, plus <c>token</c>/<c>access_token</c>/<c>accessToken</c>
    /// and an optional <c>base_url</c>/<c>baseUrl</c>. An API key and a token are mutually
    /// exclusive; configuring both throws <see cref="ValidationException"/>.
    /// </summary>
    /// <param name="config">Configuration keys and values used to construct the client options.</param>
    /// <returns>A client configured from the supplied key-value settings.</returns>
    public static AssinafyClient FromConfig(IDictionary<string, string?> config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var options = new AssinafyClientOptions
        {
            ApiKey = TryGet(config, "api_key", "apiKey"),
            Token = TryGet(config, "token", "access_token", "accessToken"),
            AccountId = TryGet(config, "account_id", "accountId"),
        };

        var baseUrl = TryGet(config, "base_url", "baseUrl");
        if (!string.IsNullOrWhiteSpace(baseUrl))
            options.BaseUrl = baseUrl;

        return new AssinafyClient(options);

        static string? TryGet(IDictionary<string, string?> c, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (c.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return null;
        }
    }

    /// <summary>Disposes the underlying <see cref="HttpClient"/> only if it was created internally.</summary>
    public void Dispose()
    {
        if (_ownsHttpClient)
            _http.Dispose();
    }

    /// <summary>
    /// Convenience helper: resolve the signers, upload a PDF, DOC, DOCX or ODT, optionally wait for
    /// it to be ready, and create an assignment in a single call.
    /// </summary>
    /// <remarks>
    /// Signers are resolved before the upload, so a signer failure leaves no document behind. A signer
    /// with an e-mail reuses the workspace contact that already has that e-mail, because the API refuses a
    /// second contact with the same e-mail. The supplied name, WhatsApp number and CPF/CNPJ must match the
    /// stored contact (ignoring case and formatting; omitted values are not compared), otherwise a
    /// <see cref="ValidationException"/> is thrown and nothing is uploaded: the helper never updates or
    /// silently replaces a contact's identity. Signers without an e-mail are created and need a WhatsApp number and channel. No request is retried.
    /// The API has no transaction spanning these calls. If a later request fails, earlier documents
    /// and signers remain available to inspect or delete; the SDK does not destroy them automatically.
    /// For collect assignments whose entries reference signers created by this helper, use
    /// <see cref="UploadAndRequestSignaturesOptions.EntriesFactory"/>; it runs after all signers are resolved and before upload,
    /// so it cannot read the new document's page IDs. When those are needed, upload, wait, place the fields and call
    /// <see cref="AssignmentResource.CreateAsync"/> instead.
    /// </remarks>
    /// <param name="options">File, signer, assignment, and optional account configuration for the operation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created document, assignment, and signer identifiers.</returns>
    public async Task<UploadAndRequestSignaturesResult> UploadAndRequestSignaturesAsync(
        UploadAndRequestSignaturesOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        BaseResource.RequireCeiling(options.MaxTotalCredits);
        AssignmentResource.ValidateApprovers(options.Approvers);
        if (options.TeamId is not null) ArgumentException.ThrowIfNullOrWhiteSpace(options.TeamId);
        ArgumentNullException.ThrowIfNull(options.FileStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.FileName);
        if (options.Signers is null || options.Signers.Count == 0)
            throw new ValidationException("At least one signer is required.");
        if (options.Signers.Any(signer => signer is null || string.IsNullOrWhiteSpace(signer.FullName)))
            throw new ValidationException("Every signer must have a full name.");
        AssignmentResource.ValidateDigitalCertificateMethod(
            options.Method,
            options.Signers.Select(signer => signer.VerificationMethod));
        AssignmentResource.ValidateSteps(options.Signers
            .DistinctBy(s => (Email: s.Email?.Trim().ToUpperInvariant(), Contact: string.IsNullOrWhiteSpace(s.Email) ? s : null))
            .Select(s => (s.Step, s.VerificationMethod)));
        foreach (var signer in options.Signers)
        {
            AssignmentResource.ValidateChannels(signer.VerificationMethod, signer.NotificationMethods, signer.Embedded);
            // A signer found by e-mail can already have the WhatsApp number stored.
            var whatsApp = (signer.NotificationMethods?.FirstOrDefault() ?? signer.VerificationMethod) == SignerChannels.Whatsapp;
            if (string.IsNullOrWhiteSpace(signer.Email) && (!whatsApp || string.IsNullOrWhiteSpace(signer.WhatsAppPhoneNumber)))
                throw new ValidationException("Every signer needs the e-mail or WhatsApp number of their notification channel.");
        }
        if (options.Entries is not null && options.EntriesFactory is not null)
            throw new ValidationException("Specify either Entries or EntriesFactory, not both.");
        if (options.Method is not (null or AssignmentMethods.Virtual or AssignmentMethods.Collect))
            throw new ValidationException("Assignment method must be virtual or collect.");
        if (options.Method == AssignmentMethods.Collect &&
            options.Entries is not { Count: > 0 } && options.EntriesFactory is null)
            throw new ValidationException("Collect assignments require field entries.");

        AssignmentResource.ValidateEntries(options.Entries, requireDisplaySettings: options.Method == AssignmentMethods.Collect);
        AssignmentResource.ValidateVisibility(options.HideSigners, options.HideSignerCount,
            options.Signers.Select(signer => signer.VerificationMethod));
        // File checks are local; run them before any signer is looked up or created.
        BaseResource.ValidateUpload(options.FileStream, options.FileName, "Document", allowOffice: true);

        var signerIds = new List<string>(options.Signers.Count);
        var signerRefs = new List<SignerRef>(options.Signers.Count);
        foreach (var signer in options.Signers)
        {
            var existing = string.IsNullOrWhiteSpace(signer.Email)
                ? null
                : await Signers.FindByEmailAsync(signer.Email, options.AccountId, cancellationToken)
                    .ConfigureAwait(false);
            if (existing is not null && !MatchesStoredContact(existing, signer))
                throw new ValidationException(
                    "A workspace contact with this signer's e-mail already exists with a different name, WhatsApp number or CPF/CNPJ. " +
                    "Update the contact with Signers.UpdateAsync, or pass its stored details.");
            var created = existing ?? await Signers.CreateAsync(
                new CreateSignerRequest
                {
                    FullName = signer.FullName,
                    Email = signer.Email,
                    GovernmentId = signer.GovernmentId,
                    WhatsAppPhoneNumber = signer.WhatsAppPhoneNumber,
                },
                options.AccountId,
                cancellationToken).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(created.Id))
                throw new SerializationException("The API returned a signer without its ID.");

            signerIds.Add(created.Id);
            signerRefs.Add(new SignerRef
            {
                Id = created.Id,
                VerificationMethod = signer.VerificationMethod,
                NotificationMethods = signer.NotificationMethods,
                Step = signer.Step,
                Embedded = signer.Embedded,
                SignAs = signer.SignAs,
            });
        }

        IReadOnlyList<AssignmentEntry>? entries = options.Entries;
        if (options.EntriesFactory is not null)
        {
            entries = options.EntriesFactory(signerIds);
            if (entries is not { Count: > 0 })
                throw new ValidationException("EntriesFactory must return at least one field entry.");
            AssignmentResource.ValidateEntries(entries, requireDisplaySettings: options.Method == AssignmentMethods.Collect);
        }

        AssignmentResource.ValidateSigners(signerRefs, options.Method == AssignmentMethods.Collect ? entries : null);
        // The API adds the owner of any placed field as a signer.
        if (entries?.SelectMany(entry => entry.Fields)
                .Any(field => !signerIds.Contains(field.SignerId.TrimEnd(), StringComparer.OrdinalIgnoreCase)) == true)
            throw new ValidationException("Every field must belong to a listed signer.");

        var document = await Documents.UploadCoreAsync(
            options.FileStream,
            options.FileName,
            options.TeamId,
            null,
            options.AccountId,
            cancellationToken).ConfigureAwait(false);

        if (options.WaitForReady ?? true)
            document = await Documents.WaitUntilReadyAsync(document.Id, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

        var assignment = await Assignments.CreateAsync(
            document.Id,
            new CreateAssignmentRequest
            {
                Method = options.Method ?? AssignmentMethods.Virtual,
                Signers = signerRefs,
                Message = options.Message,
                MaxTotalCredits = options.MaxTotalCredits,
                ExpiresAt = options.ExpiresAt,
                Reminder = options.Reminder,
                RequireScrollToEnd = options.RequireScrollToEnd,
                Approvers = options.Approvers,
                AllowHandoff = options.AllowHandoff,
                RequireSignatureImage = options.RequireSignatureImage,
                HideSigners = options.HideSigners,
                HideSignerCount = options.HideSignerCount,
                CopyReceivers = options.CopyReceivers,
                Entries = entries,
            },
            cancellationToken).ConfigureAwait(false);

        return new UploadAndRequestSignaturesResult
        {
            Document = document,
            Assignment = assignment,
            SignerIds = signerIds,
        };
    }

    private static bool MatchesStoredContact(Signer stored, UploadAndRequestSignaturesSigner requested)
    {
        static string Normalize(string? value) =>
            new((value ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

        var phone = Normalize(requested.WhatsAppPhoneNumber);
        var storedPhone = Normalize(stored.WhatsAppPhoneNumber);
        var governmentId = Normalize(requested.GovernmentId);
        return string.Equals((stored.FullName ?? string.Empty).Trim(), requested.FullName.Trim(), StringComparison.OrdinalIgnoreCase) &&
               // The API reads a number without "+" as Brazilian, so "+55" may be omitted; nothing else may.
               (phone.Length == 0 || storedPhone == phone || storedPhone == "55" + phone) &&
               (governmentId.Length == 0 || Normalize(stored.GovernmentId) == governmentId);
    }
}
