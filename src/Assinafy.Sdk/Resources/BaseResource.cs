using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Support;

namespace Assinafy.Sdk.Resources;

/// <summary>
/// Shared HTTP, serialization, error, and pagination handling for Assinafy API resources.
/// </summary>
public abstract class BaseResource
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Converters = { new FlexibleStringJsonConverter(), new ContractRecordJsonConverter() },
    };

    private readonly HttpClient _http;
    private readonly string? _defaultAccountId;
    private readonly Action<HttpRequestMessage>? _authenticate;

    /// <summary>The configured workspace ID before path or query escaping.</summary>
    private protected string? DefaultAccountId => _defaultAccountId;

    private protected BaseResource(
        HttpClient http,
        string? defaultAccountId = null,
        Action<HttpRequestMessage>? authenticate = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _defaultAccountId = defaultAccountId;
        _authenticate = authenticate;
    }

    private protected string AccountId(string? explicitAccountId = null)
    {
        var id = explicitAccountId ?? _defaultAccountId;
        return PathSegment(
            id,
            "Account ID",
            "Account ID is required. Provide it as a parameter or set a default in the client.");
    }

    private protected static string RequireId(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ValidationException($"{name} is required");

        return value;
    }

    internal static void RequireCeiling(decimal? maxTotalCredits)
    {
        if (maxTotalCredits < 0) throw new ValidationException("Maximum total credits must be non-negative.");
    }

    private protected static string PathSegment(
        string? value,
        string name,
        string? requiredMessage = null)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ValidationException(requiredMessage ?? $"{name} is required");
        if (value is "." or "..")
            throw new ValidationException($"{name} is invalid");

        return Uri.EscapeDataString(value);
    }

    /// <summary>Query-parameter name carrying a signer's access code on signer-facing endpoints.</summary>
    private protected const string SignerAccessCodeParam = "signer-access-code";

    /// <summary>Largest upload the API accepts, shared by the document and template upload routes.</summary>
    private protected const long MaximumUploadBytes = 25L * 1024L * 1024L;

    /// <summary>
    /// Reject an upload the API would refuse. Checks the extension and, for seekable streams,
    /// the bytes remaining from the current position against <see cref="MaximumUploadBytes"/>;
    /// the API enforces its own limit for every stream.
    /// </summary>
    /// <param name="fileStream">Stream whose remaining length is measured when seekable.</param>
    /// <param name="fileName">Source file name, including its extension.</param>
    /// <param name="subject">Noun used in the size-limit message, e.g. <c>Document</c> or <c>Template</c>.</param>
    /// <param name="allowOffice">Whether DOC, DOCX and ODT are accepted for conversion to PDF.</param>
    /// <returns>The MIME type matching the accepted file extension.</returns>
    internal static string ValidateUpload(Stream fileStream, string fileName, string subject, bool allowOffice = false)
    {
        ArgumentNullException.ThrowIfNull(fileStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var contentType = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".doc" when allowOffice => "application/msword",
            ".docx" when allowOffice => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".odt" when allowOffice => "application/vnd.oasis.opendocument.text",
            _ => throw new ValidationException(
                allowOffice ? "Only PDF, DOC, DOCX and ODT files are supported." : "Only PDF files are supported.",
                new Dictionary<string, object?> { ["fileName"] = fileName }),
        };

        if (!fileStream.CanSeek) return contentType;

        var remainingBytes = fileStream.Length - fileStream.Position;
        if (remainingBytes > MaximumUploadBytes)
            throw new ValidationException(
                $"{subject} file size must not exceed 25MB.",
                new Dictionary<string, object?> { ["fileName"] = fileName, ["size"] = remainingBytes });
        return contentType;
    }

    /// <summary>
    /// Build the single-part <c>file</c> multipart body used by the upload routes. The caller-owned
    /// stream is left open; the returned content is disposed with the request that carries it.
    /// </summary>
    /// <param name="fileStream">File content to send.</param>
    /// <param name="uploadName">File name sent as the part's <c>filename</c>.</param>
    /// <param name="contentType">Validated MIME type for the file.</param>
    private protected static MultipartFormDataContent BuildUploadContent(Stream fileStream, string uploadName, string contentType)
    {
        var content = new MultipartFormDataContent();
        var part = new NonDisposingStreamContent(fileStream);
        part.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        content.Add(part, "file", uploadName);
        return content;
    }

    /// <summary>Builds a single-entry query dictionary carrying the signer access code.</summary>
    private protected static Dictionary<string, string?> AccessCodeQuery(string code) =>
        new() { [SignerAccessCodeParam] = code };

    private protected static MediaTypeHeaderValue ParseContentType(string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return MediaTypeHeaderValue.TryParse(contentType, out var parsed)
            ? parsed
            : throw new ValidationException("Content type must be a valid media type.");
    }

    /// <summary>
    /// Send a request and deserialize the envelope's required <c>data</c> into
    /// <typeparamref name="T"/>. List callers should prefer <see cref="CallListBodyAsync{T}"/>,
    /// which requires the payload to be a JSON array.
    /// </summary>
    private protected async Task<T> CallAsync<T>(
        string path,
        HttpMethod method,
        object? body = null,
        CancellationToken cancellationToken = default,
        bool authenticate = true,
        string? idempotencyKey = null)
    {
        ValidateIdempotencyKey(idempotencyKey);
        return await SendEnvelopeAsync<T>(
            WithIdempotencyKey(BuildRequest(path, method, body), idempotencyKey),
            cancellationToken,
            authenticate,
            requireData: true).ConfigureAwait(false);
    }

    /// <summary>Reject a key that cannot be sent as a header. Runs before the request takes ownership of any content.</summary>
    internal static void ValidateIdempotencyKey(string? idempotencyKey)
    {
        if (idempotencyKey is not null && !HeaderValue.IsSafe(idempotencyKey, allowInnerSpaces: true))
            throw new ValidationException(
                "Idempotency key must be nonempty visible ASCII without leading or trailing whitespace.");
    }

    private static HttpRequestMessage WithIdempotencyKey(HttpRequestMessage request, string? idempotencyKey)
    {
        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }

    /// <summary>
    /// Send a request whose envelope <c>data</c> is a JSON array, returning it as a non-null
    /// read-only list. An absent or <c>null</c> payload is a response-contract error.
    /// </summary>
    private protected async Task<IReadOnlyList<T>> CallListBodyAsync<T>(
        string path,
        HttpMethod method,
        object? body = null,
        CancellationToken cancellationToken = default,
        bool authenticate = true)
    {
        var result = await SendEnvelopeAsync<List<T>>(
            BuildRequest(path, method, body),
            cancellationToken,
            authenticate,
            requireData: true).ConfigureAwait(false);

        return result;
    }

    private protected async Task<T> CallContentAsync<T>(
        string path,
        HttpMethod method,
        HttpContent content,
        CancellationToken cancellationToken = default,
        bool authenticate = true,
        string? idempotencyKey = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ValidateIdempotencyKey(idempotencyKey);
        return await SendEnvelopeAsync<T>(
            WithIdempotencyKey(BuildContentRequest(path, method, content), idempotencyKey),
            cancellationToken,
            authenticate,
            requireData: true).ConfigureAwait(false);
    }

    private protected Task CallContentVoidAsync(
        string path,
        HttpMethod method,
        HttpContent content,
        CancellationToken cancellationToken = default,
        bool authenticate = true)
    {
        ArgumentNullException.ThrowIfNull(content);
        return SendEnvelopeAsync<object>(
            BuildContentRequest(path, method, content),
            cancellationToken,
            authenticate,
            requireData: false);
    }

    private protected Task CallVoidAsync(
        string path,
        HttpMethod method,
        object? body = null,
        CancellationToken cancellationToken = default,
        bool authenticate = true)
    {
        return SendEnvelopeAsync<object>(
            BuildRequest(path, method, body),
            cancellationToken,
            authenticate,
            requireData: false);
    }

    private protected async Task<byte[]> CallBinaryAsync(
        string path,
        HttpMethod method,
        CancellationToken cancellationToken = default,
        bool authenticate = true)
    {
        using var response = await SendAsync(
            new HttpRequestMessage(method, NormalizePath(path)),
            cancellationToken,
            authenticate).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            await ParseEnvelopeAsync<object>(response, cancellationToken).ConfigureAwait(false);

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            mediaType?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) == true)
        {
            await ParseEnvelopeAsync<object>(response, cancellationToken).ConfigureAwait(false);
            throw new SerializationException("The API returned JSON where a binary response was expected.");
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    private protected async Task<PaginatedResult<T>> CallListAsync<T>(
        string path,
        IDictionary<string, string?>? queryParams = null,
        CancellationToken cancellationToken = default,
        bool authenticate = true)
    {
        var url = AppendQueryString(path, queryParams);

        using var response = await SendAsync(
            new HttpRequestMessage(HttpMethod.Get, NormalizePath(url)),
            cancellationToken,
            authenticate).ConfigureAwait(false);

        var data = await ParseEnvelopeAsync<List<T>>(
            response,
            cancellationToken,
            requireData: true).ConfigureAwait(false);

        return new PaginatedResult<T>
        {
            Data = data,
            Meta = ParsePaginationMeta(response.Headers),
        };
    }

    /// <summary>
    /// Absolute URI for a path served at the API host root, outside the <c>/v1</c> base path —
    /// used only by <c>/.well-known/oauth-protected-resource</c>, which RFC 8615 places at the root.
    /// </summary>
    /// <param name="path">Root-relative path, with or without a leading slash.</param>
    private protected Uri RootUri(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return _http.BaseAddress is { } baseAddress
            ? new Uri(baseAddress, "/" + path.TrimStart('/'))
            : throw new ValidationException("The HTTP client has no base address to resolve a root path against.");
    }

    /// <summary>
    /// Send a request whose response body is a flat JSON object rather than the API's
    /// <c>{ status, message, data }</c> envelope, and whose errors are the flat
    /// <c>{ error, error_description }</c> shape.
    /// </summary>
    /// <remarks>
    /// The OAuth endpoints follow the RFC 6749 §5.1/§5.2, OIDC §5.3.2, and RFC 9728 body contracts
    /// instead of the envelope, because no standard OAuth client library would look for
    /// <c>access_token</c> or <c>error</c> nested inside a <c>data</c> key.
    /// </remarks>
    /// <param name="requestFactory">Builds the request to send.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="authenticate">Whether to attach the configured credential.</param>
    /// <param name="requireBody">Whether an empty success body is a contract error.</param>
    private protected async Task<T?> CallUnwrappedAsync<T>(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken,
        bool authenticate,
        bool requireBody)
    {
        using var response = await SendAsync(requestFactory(), cancellationToken, authenticate).ConfigureAwait(false);
        var json = await ReadResponseTextAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw UnwrappedError(response, json);

        if (string.IsNullOrWhiteSpace(json))
        {
            return requireBody
                ? throw new SerializationException("The API returned an empty body where a JSON object was expected.")
                : default;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Expected a JSON response object.");

            if (!requireBody && document.RootElement.TryGetProperty("status", out _))
                return ParseEnvelope<T>(document.RootElement, response, requireData: true);

            return document.RootElement.Deserialize<T>(JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new SerializationException("Failed to parse the API response body as JSON.", ex);
        }
    }

    /// <summary>
    /// Map a flat OAuth error body to an <see cref="OAuthException"/>, falling back to a plain
    /// <see cref="ApiException"/> when the body is not the documented <c>{ error, ... }</c> shape:
    /// an envelope-style error keeps its message and details, anything else (for example an HTML
    /// error page from an intermediary) keeps only the status.
    /// </summary>
    private static ApiException UnwrappedError(HttpResponseMessage response, string json)
    {
        var statusCode = (int)response.StatusCode;
        if (string.IsNullOrWhiteSpace(json))
            return ApiError(response, statusCode, response.ReasonPhrase, null);

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return ApiError(response, statusCode, response.ReasonPhrase, null);
            if (!root.TryGetProperty("error", out var errorEl) || errorEl.ValueKind != JsonValueKind.String)
                return ApiError(response, statusCode, ReadMessage(root) ?? response.ReasonPhrase, ReadErrorDetails(root));

            var description = root.TryGetProperty("error_description", out var descriptionEl) &&
                              descriptionEl.ValueKind == JsonValueKind.String
                ? descriptionEl.GetString()
                : null;

            return WithRateLimit(new OAuthException(
                statusCode,
                errorEl.GetString()!,
                description,
                BearerChallenge.Parse(response).GetValueOrDefault("scope"),
                root.Clone()), response);
        }
        catch (JsonException)
        {
            return ApiError(response, statusCode, response.ReasonPhrase, null);
        }
    }

    /// <summary>
    /// Build the exception for an error response. A response carrying an RFC 6750
    /// <c>WWW-Authenticate: Bearer</c> challenge with an <c>error</c> auth-param — how the API
    /// reports an OAuth token that lacks a required scope — becomes an
    /// <see cref="OAuthException"/>, so callers can tell "reconnect asking for this permission"
    /// apart from every other 403.
    /// </summary>
    private static ApiException ApiError(
        HttpResponseMessage response,
        int statusCode,
        string? message,
        JsonElement? details)
    {
        var challenge = BearerChallenge.Parse(response);
        return WithRateLimit(challenge.TryGetValue("error", out var error)
            ? new OAuthException(
                statusCode,
                error,
                challenge.GetValueOrDefault("error_description") ?? message,
                challenge.GetValueOrDefault("scope"),
                details)
            : new ApiException(statusCode, message, details), response);
    }

    /// <summary>
    /// Copy the <c>X-Rate-Limit-Limit</c>, <c>X-Rate-Limit-Remaining</c>, <c>X-Rate-Limit-Reset</c>
    /// (seconds), and <c>Retry-After</c> response headers onto the exception.
    /// </summary>
    private static ApiException WithRateLimit(ApiException exception, HttpResponseMessage response)
    {
        var headers = response.Headers;
        exception.RateLimitLimit = ReadIntHeader(headers, "x-rate-limit-limit");
        exception.RateLimitRemaining = ReadIntHeader(headers, "x-rate-limit-remaining");
        exception.RateLimitReset = ReadIntHeader(headers, "x-rate-limit-reset") is int reset
            ? TimeSpan.FromSeconds(reset)
            : null;

        var retryAfter = headers.RetryAfter;
        exception.RetryAfter = retryAfter?.Delta ?? (retryAfter?.Date is { } date
            ? TimeSpan.FromTicks(Math.Max(0, (date - DateTimeOffset.UtcNow).Ticks))
            : null);
        return exception;
    }

    private static int? ReadIntHeader(HttpResponseHeaders headers, string name) =>
        headers.TryGetValues(name, out var values) &&
        int.TryParse(values.FirstOrDefault(), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? n
            : null;

    private async Task<T> SendEnvelopeAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken,
        bool authenticate,
        bool requireData)
    {
        using var response = await SendAsync(request, cancellationToken, authenticate).ConfigureAwait(false);
        return await ParseEnvelopeAsync<T>(response, cancellationToken, requireData).ConfigureAwait(false);
    }

    /// <summary>Send <paramref name="request"/> once and dispose it. Nothing is retried.</summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken,
        bool authenticate)
    {
        using var disposeRequest = request;
        try
        {
            if (_http.DefaultRequestHeaders.Contains("Authorization") ||
                _http.DefaultRequestHeaders.Contains("X-Api-Key") ||
                _http.DefaultRequestHeaders.Contains("Cookie"))
                throw new ValidationException("HttpClient default headers must not contain Authorization, X-Api-Key, or Cookie. Configure credentials through AssinafyClientOptions instead.");

            if (_http.DefaultRequestHeaders.Contains("Idempotency-Key"))
                throw new ValidationException("Set Idempotency-Key per request, never on HttpClient default headers.");

            if (authenticate)
                _authenticate?.Invoke(request);
            return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (AssinafyException) { throw; }
        catch (HttpRequestException ex)
        {
            throw new NetworkException($"Network error: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient.Timeout, or a cancellation the caller did not request (handler or transport).
            // The caller's own cancellation keeps its platform exception type.
            throw new NetworkException(
                ex.InnerException is TimeoutException ? "Request timed out" : "Request was canceled by the transport", ex);
        }
    }

    private static HttpRequestMessage BuildRequest(
        string path,
        HttpMethod method,
        object? body)
    {
        if (body is null)
            return new HttpRequestMessage(method, NormalizePath(path));

        try
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            return new HttpRequestMessage(method, NormalizePath(path))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new SerializationException("Failed to serialize the API request body as JSON.", ex);
        }
    }

    private static HttpRequestMessage BuildContentRequest(
        string path,
        HttpMethod method,
        HttpContent content)
    {
        return new HttpRequestMessage(method, NormalizePath(path)) { Content = content };
    }

    internal static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ValidationException("Request path is required.");
        if (path[0] is '/' or '\\' || path.Contains("://", StringComparison.Ordinal))
            throw new ValidationException("Request path must be relative to the configured API base URL.");

        return path;
    }

    private static async Task<T> ParseEnvelopeAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        bool requireData = false)
    {
        var json = await ReadResponseTextAsync(response, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(json))
        {
            if (response.IsSuccessStatusCode)
                throw new SerializationException("The API returned an empty success response instead of a JSON envelope.");
            throw ApiError(response, (int)response.StatusCode, response.ReasonPhrase, null);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return ParseEnvelope<T>(document.RootElement, response, requireData);
        }
        catch (JsonException ex)
        {
            // A non-JSON body (e.g. an HTML 5xx from an intermediary proxy/CDN) or a payload whose
            // shape does not match T. Keep every failure inside the AssinafyException hierarchy rather
            // than leaking a raw System.Text.Json.JsonException.
            if (!response.IsSuccessStatusCode)
                throw ApiError(response, (int)response.StatusCode, response.ReasonPhrase, null);

            throw new SerializationException("Failed to parse the API response body as JSON.", ex);
        }
    }

    private static async Task<string> ReadResponseTextAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.InnerException is ArgumentException)
        {
            if (!response.IsSuccessStatusCode)
                throw ApiError(response, (int)response.StatusCode, response.ReasonPhrase, null);

            throw new SerializationException("Failed to decode the API response body.", ex);
        }
    }

    private static T ParseEnvelope<T>(JsonElement root, HttpResponseMessage response, bool requireData)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            if (!response.IsSuccessStatusCode)
                throw ApiError(response, (int)response.StatusCode, response.ReasonPhrase, null);

            throw new JsonException("Expected a JSON response object.");
        }

        if (!root.TryGetProperty("status", out var statusEl) ||
            statusEl.ValueKind != JsonValueKind.Number ||
            !statusEl.TryGetInt32(out var status))
        {
            if (!response.IsSuccessStatusCode)
                throw ApiError(
                    response,
                    (int)response.StatusCode,
                    ReadMessage(root) ?? response.ReasonPhrase,
                    ReadErrorDetails(root));

            throw new JsonException("Expected the API success envelope to contain an integer status.");
        }

        var message = ReadMessage(root);
        if (status >= 400 || !response.IsSuccessStatusCode)
        {
            var errorStatus = status >= 400 ? status : (int)response.StatusCode;
            throw ApiError(response, errorStatus, message, ReadErrorDetails(root));
        }

        if (status is < 200 or >= 300)
            throw new JsonException("Expected a successful API envelope status between 200 and 299.");

        if (!root.TryGetProperty("data", out var dataEl) || dataEl.ValueKind == JsonValueKind.Null)
        {
            if (requireData)
                throw new JsonException("Expected the API success envelope to contain non-null data.");

            return default!;
        }

        return dataEl.Deserialize<T>(JsonOptions) ??
               (requireData ? throw new JsonException("Expected the API success envelope to contain non-null data.") : default!);
    }

    private static string? ReadMessage(JsonElement root)
    {
        if (root.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String)
            return msgEl.GetString();

        if (root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
            return nameEl.GetString();

        return null;
    }

    private static JsonElement? ReadErrorDetails(JsonElement root)
    {
        if (root.TryGetProperty("restrictions", out _) ||
            root.TryGetProperty("errors", out _) ||
            root.TryGetProperty("code", out _))
            return root.Clone();

        return root.TryGetProperty("data", out var data) && data.ValueKind != JsonValueKind.Null
            ? data.Clone()
            : null;
    }

    private protected static string AppendQueryString(string path, IDictionary<string, string?>? queryParams)
    {
        if (queryParams is null || queryParams.Count == 0) return path;

        var pairs = queryParams
            .Where(kvp => !string.IsNullOrWhiteSpace(kvp.Value))
            .Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value!)}")
            .ToArray();

        if (pairs.Length == 0) return path;

        var separator = path.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{path}{separator}{string.Join("&", pairs)}";
    }

    private static PaginationMeta? ParsePaginationMeta(HttpResponseHeaders headers)
    {
        var currentPage = ReadIntHeader(headers, "x-pagination-current-page");
        var perPage = ReadIntHeader(headers, "x-pagination-per-page");
        var total = ReadIntHeader(headers, "x-pagination-total-count");
        var lastPage = ReadIntHeader(headers, "x-pagination-page-count");

        if (currentPage is null && perPage is null && total is null && lastPage is null)
            return null;

        return new PaginationMeta
        {
            CurrentPage = currentPage,
            PerPage = perPage,
            Total = total,
            LastPage = lastPage,
        };
    }
}
