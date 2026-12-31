# Assinafy .NET SDK

*[Leia em português](README.md) · English*

Use `AssinafyClient` to send documents for approval and signature through the
[Assinafy API](https://api.assinafy.com.br/v1/docs), embed signing in your app, manage
contracts and retention, and receive webhooks. The SDK handles authentication, pagination,
response envelopes and API errors.

Targets `net10.0` (.NET 10 LTS). It authenticates with an API key or an OAuth access token only.

## Contents

1. [Installation](#installation)
2. [Credentials and environments](#credentials-and-environments)
3. [Creating a client](#creating-a-client)
4. [OAuth 2.1 for multi-workspace apps](#oauth-21-for-multi-workspace-apps)
5. [Dependency injection](#dependency-injection)
6. [How requests and responses work](#how-requests-and-responses-work)
7. [Error handling](#error-handling)
8. [The signature lifecycle](#the-signature-lifecycle)
9. [Documents](#documents)
10. [Templates](#templates)
11. [Signers](#signers)
12. [Assignments](#assignments)
13. [The signer-facing flow](#the-signer-facing-flow)
14. [Signature images](#signature-images)
15. [Public documents](#public-documents)
16. [Tags](#tags)
17. [Fields](#fields)
18. [Webhooks](#webhooks)
19. [Accounts and users](#accounts-and-users)
20. [Reference tables](#reference-tables)
21. [Testing](#testing)
22. [Support matrix and versioning](#support-matrix-and-versioning)
23. [Further reading](#further-reading)
24. [Contract lifecycle management](#contract-lifecycle-management)
25. [Envelopes](#envelopes)
26. [Embedded signing](#embedded-signing)
27. [Scheduled sends, watchers and delivery status](#scheduled-sends-watchers-and-delivery-status)
28. [Teams and workspace identity](#teams-and-workspace-identity)
29. [Retention and availability](#retention-and-availability)
30. [Approvals and participant changes](#approvals-and-participant-changes)

## Installation

```bash
dotnet add package Assinafy.Sdk --version 3.7.0
```

The package requires .NET 10 (LTS, supported until November 2028); it also runs on .NET 11.
Contributors use the .NET SDK pinned in [`global.json`](global.json) (10.0.405).

## Credentials and environments

Assinafy accepts either credential:

| Credential | Sent as | Obtained from | Use for |
|---|---|---|---|
| API key | `X-Api-Key` header | The Assinafy web app (user settings) | Server-to-server integrations in **your own** workspace |
| OAuth token | `Authorization: Bearer …` | `OAuth.ExchangeCodeAsync` | An app acting in **someone else's** workspace, with their permission |

`ApiKey` and `Token` are mutually exclusive; supplying both throws a `ValidationException`, as does a
value with whitespace or non-ASCII characters. User login, passwords, two-factor authentication and
API-key management belong to the Assinafy web app, not to integrations. An OAuth access token is
supplied as `Token` — see
[OAuth 2.1 for multi-workspace apps](#oauth-21-for-multi-workspace-apps). Create a *separate*
user for an API-key integration so it can be granted only the access it needs, and never commit the
key. Results carrying credentials or bearer links redact those values from `ToString()`.

Develop against the sandbox, then switch a single option to go live:

| Environment | API base URL | Web app |
|---|---|---|
| Sandbox | `https://sandbox.assinafy.com.br/v1` | `https://app-sandbox.assinafy.com.br` |
| Production (default) | `https://api.assinafy.com.br/v1` | `https://app.assinafy.com.br` |

Most endpoints are scoped to a workspace **account**. Set `AccountId` once on the client and every
account-scoped method uses it; each of those methods also takes an optional `accountId` override.
`Accounts.ListAsync()` discovers the IDs available to the current credential.

## Creating a client

Use **.NET 10 LTS** for new applications. Every method's parameters, request bodies, responses,
and errors are listed in [docs/API.md](docs/API.md#sdk-method-index).

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

using var client = new AssinafyClient(new AssinafyClientOptions
{
    ApiKey = Environment.GetEnvironmentVariable("ASSINAFY_API_KEY"),
    AccountId = Environment.GetEnvironmentVariable("ASSINAFY_ACCOUNT_ID"),
    BaseUrl = "https://sandbox.assinafy.com.br/v1",   // omit for production
    Timeout = TimeSpan.FromSeconds(30),               // default
});
```

Two shorthands exist for common cases:

```csharp
using var fromArgs = AssinafyClient.Create(apiKey, accountId);

using var fromSettings = AssinafyClient.FromConfig(new Dictionary<string, string?>
{
    ["api_key"] = configuration["Assinafy:ApiKey"],
    ["account_id"] = configuration["Assinafy:AccountId"],
});
```

`FromConfig` accepts snake_case or camelCase keys (`api_key`/`apiKey`, `account_id`/`accountId`,
`token`/`access_token`/`accessToken`, `base_url`/`baseUrl`).

**Lifetime.** `AssinafyClient` is thread-safe and holds a pooled `HttpClient`. Create one per
application and reuse it; creating one per request exhausts sockets. Dispose it only when it owns
its transport — the constructors above do; the `HttpClient` overload does not, leaving that client's
lifetime to you.

**Transport hardening.** `BaseUrl` must be an absolute HTTPS URL whose path is exactly `/v1`; user
info, extra path segments, query strings, and fragments are rejected. An SDK-owned transport
disables automatic redirects, because .NET forwards custom headers such as `X-Api-Key` to a
redirect target. If you supply your own `HttpClient`, its `BaseAddress` must match `BaseUrl` and
**you** must disable redirects on its primary handler:

```csharp
using var http = new HttpClient(AssinafyClient.CreatePrimaryHandler())
{
    BaseAddress = new Uri("https://sandbox.assinafy.com.br/v1/"),   // note the trailing slash
};
using var client = new AssinafyClient(
    new AssinafyClientOptions
    {
        ApiKey = apiKey,
        AccountId = accountId,
        BaseUrl = "https://sandbox.assinafy.com.br/v1",
    },
    http);
```

`AssinafyClient.CreatePrimaryHandler()` returns exactly the handler the SDK uses for its own
transport — redirects and cookies disabled, five-minute pooled connection lifetime, and TLS 1.2 or 1.3 only,
because Assinafy refuses older protocols during the handshake (a `NetworkException`, never an HTTP
status).

Credentials are attached per request; the SDK never stores credentials in default headers.
Requests reject a supplied transport with `Authorization`, `X-Api-Key`, `Cookie` or `Idempotency-Key` in its default
headers. Configure credentials through `AssinafyClientOptions`. The SDK adds `Accept` and `User-Agent` when absent.
Its `Timeout` is left untouched — set it yourself.

## OAuth 2.1 for multi-workspace apps

Use OAuth when **other people** connect your application to **their own** Assinafy workspace, so you
never handle their password or API key. Automating your own workspace needs none of this — keep
using an API key.

| | API key | OAuth |
|---|---|---|
| Acts on | Your own workspace | Someone else's, with their permission |
| Can do | Everything your account can | Only the scopes the user approved |
| User can switch it off | No | Yes, at any time |

The flow spans two hosts on purpose: the approval page belongs to the authorization server
(`https://auth.assinafy.com.br`), while every call your code makes — the token exchange included —
belongs to this API. Register the application under **Integrations → OAuth apps** in the
Assinafy app; redirect URIs must use HTTPS without a fragment and match character for character, so
`…/callback` and `…/callback/` are different URIs.

### 1. Start the connection

PKCE is mandatory for every application, confidential ones included. Create a new pair per attempt
and keep both values in the user's session:

```csharp
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;

var pkce = OAuthResource.CreatePkcePair();     // 256-bit verifier + its S256 challenge
var state = OAuthResource.CreateState();       // CSRF protection

HttpContext.Session.SetString("assinafy_verifier", pkce.CodeVerifier);
HttpContext.Session.SetString("assinafy_state", state);

var authorizationUrl = OAuthResource.BuildAuthorizationUrl(new OAuthAuthorizationRequest
{
    ClientId = clientId,
    RedirectUri = "https://myapp.example.com/oauth/callback",
    Scopes =
    [
        OAuthScopes.DocumentsRead,
        OAuthScopes.DocumentsWrite,
        OAuthScopes.OfflineAccess,      // ask for this to receive a refresh token
    ],
    State = state,
    CodeChallenge = pkce.CodeChallenge,
});

return Redirect(authorizationUrl.ToString());   // a full page navigation, never an AJAX call
```

### 2. Handle the redirect and exchange the code

The user comes back with `?code=…&state=…&iss=…`, or `?error=access_denied&…` if they declined.
Validate `state` and `iss` **before anything else** — if either differs, the response is not yours.
The code is single-use and expires 60 seconds after approval, so exchange it from your server
straight away:

```csharp
if (state is null ||
    state != HttpContext.Session.GetString("assinafy_state") ||
    iss != OAuthResource.DefaultIssuer)
    return BadRequest();

var verifier = HttpContext.Session.GetString("assinafy_verifier");
HttpContext.Session.Remove("assinafy_state");
HttpContext.Session.Remove("assinafy_verifier");

if (error is not null)          // access_denied, invalid_scope, invalid_request, …
    return View("ConnectionFailed", error);

var tokens = await oauth.OAuth.ExchangeCodeAsync(new OAuthCodeExchangeRequest
{
    Code = code,
    RedirectUri = "https://myapp.example.com/oauth/callback",
    CodeVerifier = verifier!,
    ClientId = clientId,
    ClientSecret = clientSecret,    // omit entirely for a public application
});
```

`oauth` is a client your application creates once, as
`new AssinafyClient(new AssinafyClientOptions())`, and uses only for token and revoke calls. It
needs no credential, since those endpoints authenticate with the application's own, and it owns its
transport, so no retry or hedging handler can resend a one-time code or a refresh token (see
[Dependency injection](#dependency-injection)). Read `tokens.Scope` rather than assuming the
request was granted in full:

```csharp
if (!tokens.HasScope(OAuthScopes.DocumentsWrite))
    return View("ReconnectWithWriteAccess");
```

### 3. Find the workspace, then call the API

A token belongs to the **one** workspace the user picked. With an OAuth token the workspace list
returns exactly that workspace — store its ID beside the tokens:

```csharp
using var client = new AssinafyClient(new AssinafyClientOptions { Token = tokens.AccessToken });

var accounts = await client.Accounts.ListAsync();
var accountId = accounts[0].Id;                 // the workspace the user connected

var documents = await client.Documents.ListAsync(accountId: accountId);
```

Calling any other workspace returns `403`, even another one the same user belongs to. If a customer
uses several workspaces, connect each separately and keep tokens per workspace.

### 4. Refresh, and handle a missing scope

Access tokens last one hour. With `offline_access` you can renew without the user: when a call
answers `401`, refresh once, then repeat the call with a client built from the new access token,
because a client keeps the token it was constructed with:

```csharp
var sent = await LoadRefreshTokenAsync(connectionId);   // under this connection's refresh lock

OAuthTokenResult refreshed;
try
{
    refreshed = await oauth.OAuth.RefreshTokenAsync(new OAuthRefreshRequest
    {
        RefreshToken = sent,
        ClientId = clientId,
        ClientSecret = clientSecret,
    });
}
catch (OAuthException ex) when (ex.Error == "invalid_grant")
{
    // The grant is spent or the user reconnected with different permissions.
    return Redirect(BuildReconnectUrl(null));
}

await SaveTokensAsync(connectionId, refreshed);   // do this FIRST: refresh tokens rotate

using var client = new AssinafyClient(new AssinafyClientOptions { Token = refreshed.AccessToken });
```

> **Using a retired refresh token disconnects the user.** Every refresh returns a new refresh token
> and invalidates the old one; `RefreshTokenAsync` throws a `SerializationException` when a response
> carries no new one. A replayed token cannot be told apart from a stolen one, so it ends the whole
> connection. Persist the new token before doing anything else, refresh one at a time per
> connection, and never resend a refresh token automatically, from your own code or through a
> retry handler. A refresh token is valid for 30 days and every refresh returns a new one with a
> fresh 30 days, so a connection expires only if your app goes 30 days without refreshing; after
> that, the user must connect again.

**If a refresh fails**, the server may still have rotated the token: a timeout or a lost response
looks the same as a request that never arrived. Re-read your stored token and continue only if
another worker has saved a *different* one. If it is still the token you sent, never send it again:
treat the connection as uncertain and ask the user to connect again. Only failures that provably
happened before the request was sent are safe to retry — DNS resolution, a refused connection, or
the TLS handshake, which surface as a `NetworkException` whose inner `HttpRequestException` has an
`HttpRequestError` of `NameResolutionError`, `ConnectionError`, or `SecureConnectionError`.

A missing scope normally returns `403` with a Bearer challenge. For checks without a challenge,
inspect `ApiException.Code == "InsufficientScope"` and `ApiMessage`. Listing scheduled sends needs
both `documents:read` and `documents:write`. Userinfo needs `openid`. Estimating and creating documents
from templates require `templates:write`. Reconnect only for grantable scopes enabled for the app.
The server never grants `account:write`. An inactive membership (`InactiveWorkspaceMember`) requires
workspace action.

```csharp
try
{
    await client.Documents.UploadAsync(pdf, "contract.pdf", accountId);
}
catch (OAuthException ex) when (ex.Error == "insufficient_scope" && ex.Scope is not (null or "account:write"))
{
    // Reconnect requesting ex.Scope — do not retry, the answer will not change.
    return Redirect(BuildReconnectUrl(ex.Scope));
}
```

### 5. Disconnect

When a user disconnects in your product, revoke the token instead of only deleting your copy.
Revoking a refresh token ends the whole connection, and the endpoint answers `200` whatever the
token's state, one a refresh has already retired included, so a stale copy gives no sign of whether
the connection ended. Read the token from storage immediately before the call, under the same
per-connection lock you refresh with:

```csharp
var current = await LoadRefreshTokenAsync(connectionId);   // under this connection's refresh lock

await oauth.OAuth.RevokeAsync(new OAuthRevokeRequest
{
    Token = current,
    ClientId = clientId,
    ClientSecret = clientSecret,
    TokenTypeHint = "refresh_token",
});
```

### Scopes

| `OAuthScopes` constant | Value | Lets your app |
|---|---|---|
| `DocumentsRead` | `documents:read` | Read documents, their signers, assignments, activity, WhatsApp histories, and webhook types/history |
| `DocumentsWrite` | `documents:write` | Create documents and send them for signature |
| `TemplatesRead` | `templates:read` | Read templates |
| `TemplatesWrite` | `templates:write` | Create and change templates |
| `AccountRead` | `account:read` | Read the workspace profile, theme, logo, and webhook subscription |
| `TeamsRead` | `teams:read` | List workspace teams |
| `TeamsWrite` | `teams:write` | Manage teams, membership and bulk filing as a workspace owner |
| `WebhooksWrite` | `webhooks:write` | Configure and deactivate the workspace webhook subscription |
| `OpenId` | `openid` | Receive an `id_token` identifying the user |
| `Profile` | `profile` | Read the user's name |
| `Email` | `email` | Read the user's email and whether it is verified |
| `OfflineAccess` | `offline_access` | Receive a refresh token |

Request the minimum: the user approves everything or nothing, and `documents:write` can spend the
workspace's notification credits. OAuth apps cannot change workspace membership, billing or credential visibility.

### OpenID Connect and discovery

Request `openid` (plus `profile` and/or `email`) to receive a signed `id_token`, and read the
claims back from the userinfo endpoint:

```csharp
var who = await client.OAuth.GetUserInfoAsync();
Console.WriteLine($"{who.Sub} · {who.Name} · {who.Email} (verified: {who.EmailVerified})");
```

Validate an `id_token` with any OpenID Connect library: `RS256`, keys at
`https://auth.assinafy.com.br/.well-known/jwks.json` matched by `kid`, `iss` equal to
`OAuthResource.DefaultIssuer`, `aud` equal to your `client_id`, `exp` in the future, and `nonce`
equal to the one you sent, if any.

Rather than hard-coding endpoints, discover them:

```csharp
var metadata = await client.OAuth.GetProtectedResourceMetadataAsync();
// metadata.AuthorizationServers[0] → fetch its /.well-known/oauth-authorization-server
```

### Token-endpoint errors

| `Error` | Usual cause | What to do |
|---|---|---|
| `invalid_grant` | Code expired or already used; wrong `code_verifier` or `redirect_uri`; refresh token spent, or the user reconnected with different permissions | Send the user through the flow again |
| `invalid_client` | Wrong `client_id` or secret, or the application is disabled | Fix the configuration |
| `invalid_target` | `resource` disagrees with the authorized value | Send the same `Resource` to both endpoints |
| `unsupported_grant_type` | Unknown grant; ordinary apps use `authorization_code` or `refresh_token` | Fix the call |
| `insufficient_scope` | A `403` on an ordinary endpoint; the token lacks the permission in `Scope` | Reconnect requesting that scope |

New applications are unverified: the approval screen says so and they connect to at most 25
workspaces. The authorize and token endpoints accept 50 requests per minute per IP.

### Internal-service token exchange

`OAuth.ExchangeSubjectTokenAsync` implements the documented RFC 8693 grant for confidential
internal-service clients provisioned by Assinafy. Ordinary marketplace, public, and confidential
applications receive `invalid_client` for this grant and use the PKCE flow above. It accepts
`OAuthTokenExchangeRequest` and returns `OAuthTokenResult`, including `IssuedTokenType`, without
a refresh token. The issued token keeps the original client's identity. Full payloads are in
[docs/API.md](docs/API.md#post-v1oauthtoken).

## Dependency injection

The package has **no NuGet dependencies** and ships no container adapter, so it never drags a
`Microsoft.Extensions.*` version into your application. Register it with the DI stack you already
have — the `HttpClient` constructor is the extension point:

```csharp
builder.Services
    .AddHttpClient("Assinafy", http =>
    {
        http.BaseAddress = new Uri("https://api.assinafy.com.br/v1/");   // note the trailing slash
        http.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(AssinafyClient.CreatePrimaryHandler)
    .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

builder.Services.AddSingleton(serviceProvider => new AssinafyClient(
    new AssinafyClientOptions
    {
        ApiKey = builder.Configuration["Assinafy:ApiKey"],
        AccountId = builder.Configuration["Assinafy:AccountId"],
        BaseUrl = "https://api.assinafy.com.br/v1",
    },
    serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("Assinafy")));
```

Then inject `AssinafyClient` anywhere. Four details matter:

- **`ConfigurePrimaryHttpMessageHandler(AssinafyClient.CreatePrimaryHandler)`** disables automatic
  redirects, so an API key is never forwarded to a redirect target. Do not skip it.
- **`SetHandlerLifetime(Timeout.InfiniteTimeSpan)`** — the singleton captures one `HttpClient`, so it
  cannot observe factory handler rotation. `CreatePrimaryHandler` recycles connections through
  `PooledConnectionLifetime` instead, which is what keeps DNS changes visible.
- **`BaseAddress` must match `BaseUrl`**, with a trailing slash on the `Uri`.
- **Set `Timeout` on the `HttpClient`.** The `AssinafyClientOptions.Timeout` value is ignored for a
  supplied client, because the SDK does not mutate a transport it does not own.

Resilience policies and extra handlers chain onto the `IHttpClientBuilder` as usual. Limit retries
to safe methods: the standard handler retries every method by default, and repeating a `POST` can,
for example, upload the same document twice. Install `Microsoft.Extensions.Http.Resilience` in your
application to use it:

```csharp
using Microsoft.Extensions.Http.Resilience;   // 9.8+: older versions still retry timeouts

builder.Services
    .AddHttpClient("Assinafy", http =>
    {
        http.BaseAddress = new Uri("https://api.assinafy.com.br/v1/");
        http.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(AssinafyClient.CreatePrimaryHandler)
    .AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());
```

Do not dispose the resolved client yourself; `IHttpClientFactory` owns the transport.

**Keep OAuth token and revoke calls off the factory.** Resending `POST /oauth/token` replays a
one-time code or a refresh token that may already have rotated, which disconnects the user, and
configuring the handlers you add cannot rule that out: a retry or hedging handler registered with
`ConfigureHttpClientDefaults` applies to every client the factory creates, a separate named client
included; a hedging handler (`AddStandardHedgingHandler`) sends parallel copies by design; and
`Microsoft.Extensions.Http.Resilience` before 9.8 retried timeouts even with
`DisableForUnsafeHttpMethods`. A client constructed without an `HttpClient` owns a transport the
factory never touches — `CreatePrimaryHandler()` and no other handler — so register one for
`ExchangeCodeAsync`, `RefreshTokenAsync`, and `RevokeAsync`:

```csharp
builder.Services.AddKeyedSingleton("AssinafyOAuth", (_, _) =>
    new AssinafyClient(new AssinafyClientOptions()));   // no credential of its own
```

Inject it as `[FromKeyedServices("AssinafyOAuth")] AssinafyClient oauth`.

## How requests and responses work

**Response envelopes.** Normal JSON responses use `{ status, message, data }`. OAuth token,
userinfo and discovery responses use flat JSON. Revocation checks the acknowledgment envelope
and also accepts an empty response. Downloads return bytes. For normal JSON, your
method returns the `data` payload, already typed. A `status` of 400 or above becomes an
`ApiException` regardless of the HTTP status line, so a "200 OK" carrying an error envelope still
throws.

**Naming.** Request and response bodies generally use `snake_case`, handled for you. The signer
sign body uses camelCase; `SignAssignmentValue` applies that automatically. Notification preference
and policy dictionaries preserve the exact PascalCase event codes returned by the API.

**Lists.** Two shapes exist, and the return type tells you which:

- `IReadOnlyList<T>` — the endpoint returns an array (statistics, event types, field types,
  statuses), or the SDK reads every page for you (`Tags.ListAsync` and `ListExpandedAsync`).
- `PaginatedResult<T>` — the endpoint pages. `Data` holds the page; `Meta` carries `CurrentPage`,
  `PerPage`, `Total`, and `LastPage`, parsed from the `X-Pagination-*` response headers. `Meta` is
  `null` when the response carried no such headers.

Document activities are paginated. Use the `ActivitiesAsync` overload taking
`DocumentActivityListParams` to retain pagination metadata; the legacy overload returns the first
page as an array.

**Idempotency.** Set `IdempotencyKey` on the request for `Accounts.CreateAsync`, `Signers.CreateAsync`,
`Tags.CreateAsync`, `Teams.CreateAsync`, `Fields.CreateAsync`, `Assignments.CreateAsync` and
`Documents.UploadWithOptionsAsync`, on `CreateDocumentFromTemplateOptions`, or pass it to
`Envelopes.CreateAsync`. Persist one new key per intended creation and reuse it only after an uncertain
response: the API returns what the first call created, without charging again. A first call still
running answers 409 `IdempotencyKeyInUse`, and a deleted result answers 404. An OAuth token without
the matching read scope has its key ignored. The SDK sends the key as a header and never retries.

```csharp
await using var file = File.OpenRead("contract.pdf");
var uploaded = await client.Documents.UploadWithOptionsAsync(file, "contract.pdf",
    new UploadDocumentOptions { IdempotencyKey = "contract-2026-0042-upload" });
```

Paging parameters are `page` (1-based) and `per-page` (20 by default, at most 50), alongside `search` and `sort`
where the endpoint supports them:

```csharp
var filters = new Dictionary<string, string?>
{
    ["status"] = "pending_signature",
    ["sort"] = "-created_at",
    ["page"] = "1",
    ["per-page"] = "50",
};
var page = await client.Documents.ListAsync(filters);

Console.WriteLine($"{page.Data.Count} of {page.Meta?.Total} documents");

while (page.Meta is { CurrentPage: int current, LastPage: int last } && current < last)
{
    filters["page"] = (current + 1).ToString();
    page = await client.Documents.ListAsync(filters);
    // …process page.Data
}
```

**Cancellation and timeouts.** Every method takes a trailing `CancellationToken`. A client-side
timeout surfaces as `NetworkException`; a token you cancelled yourself propagates as
`OperationCanceledException`, unchanged.

**Rate limiting.** Check `ApiException.Code` on a 429. `FreePlanEmailLimit` means the daily signer
email allowance is exhausted. An invitation batch larger than the daily limit may return 429 without
a code. Reduce that batch. Honor `RetryAfter` on rate limits and avoid automatic retries of writes. `ApiException` carries
`RetryAfter` (the `429` `Retry-After` header) and `RateLimitLimit`, `RateLimitRemaining`, and
`RateLimitReset` (the `X-Rate-Limit-*` headers).
`Documents.WaitUntilReadyAsync` is the one exception: it treats `404`, `429`, and `5xx` as transient
while polling.

## Error handling

Every SDK-specific exception derives from `AssinafyException`:

| Exception | Raised when | Key members |
|---|---|---|
| `ValidationException` | The SDK rejects input before sending it, or a multi-step helper stops: earlier steps of `UploadAndRequestSignaturesAsync` can have created contacts, and `WaitUntilReadyAsync` reports terminal statuses and timeouts | `Code` (when present), `Details` (field-level) |
| `ApiException` | The API returned an error status or envelope | `StatusCode`, `ApiMessage`, `Code` (API error code), `Details`, rate-limit headers |
| `OAuthException` | The failure carries a machine-readable OAuth error code, from an OAuth endpoint or an `insufficient_scope` challenge on any endpoint. Derives from `ApiException` | `Error`, `ErrorDescription`, `Scope` |
| `NetworkException` | Connection, DNS, or TLS failure, a timeout, or a cancellation the caller did not request | `InnerException` |
| `SerializationException` | A body could not be serialized, or a success response did not match the expected envelope or payload | `InnerException` |

Standard .NET argument, cancellation, disposal, and stream exceptions keep their platform types.

```csharp
try
{
    await client.Documents.GetAsync(documentId);
}
catch (ApiException ex) when (ex.StatusCode == 404)
{
    Console.WriteLine($"Not found: {ex.ApiMessage}");
}
catch (ApiException ex) when (ex.Code == "FreePlanEmailLimit")
{
    // The free plan's daily signer e-mail allowance is spent; ex.RetryAfter says when it resets.
}
catch (ApiException ex) when (ex.StatusCode == 429)
{
    // Rate limited: wait ex.RetryAfter before sending again. The SDK never retries.
}
catch (ApiException ex)
{
    Console.WriteLine($"{ex.StatusCode}: {ex.ApiMessage}");
    Console.WriteLine(ex.Details?.GetRawText());   // structured field errors, when supplied
}
catch (NetworkException ex)
{
    Console.WriteLine($"Transport failure: {ex.Message}");
}
```

## The signature lifecycle

A signature request moves through five stages. Everything else in this SDK supports one of them.

```mermaid
flowchart TD
    A[API key or workspace OAuth connection] --> B[Upload PDF, DOC, DOCX or ODT]
    B --> C[Wait for metadata_ready]
    C --> D[Create signers and estimate cost]
    D --> E[Create assignment and send invitations]
    E --> M[Confirm signer data and accept terms]
    M --> F{Signer verification}
    F --> G[Email or WhatsApp OTP]
    F --> H[A1 or A3 certificate through Web PKI]
    F --> N[Identity document, face match and liveness]
    N --> I
    G --> I[Sign]
    H --> J[Start and complete certificate signing]
    I --> R{Identity review pending?}
    J --> R
    R -->|No| K[document_ready webhook and certificated status]
    R -->|Yes| P[pending_identity_review]
    P --> Q[Human review in the workspace]
    Q -->|Approve all| K
    Q -->|Reject| X[Cancel document and notify]
    K --> L[Download signed PDF, PAdES or bundle]
```

1. **Upload** a PDF, DOC, DOCX or ODT into a workspace, producing a document in `uploaded` status.
2. **Wait** for the platform to normalize it and extract pages (`metadata_ready`).
3. **Create signers** — reusable people records belonging to the workspace.
4. **Create an assignment**, binding signers to the document. This is what sends the invitations.
5. **Signers sign**, and once the last one finishes and every identity review is approved, the
   document becomes `certificated` and its signed artifacts become downloadable. An open review
   keeps it in `pending_identity_review`.

End to end:

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

using var client = new AssinafyClient(new AssinafyClientOptions
{
    ApiKey = Environment.GetEnvironmentVariable("ASSINAFY_API_KEY"),
    AccountId = Environment.GetEnvironmentVariable("ASSINAFY_ACCOUNT_ID"),
});

// 1–2. Upload and wait for the document to be ready.
await using var pdf = File.OpenRead("contract.pdf");
var document = await client.Documents.UploadAsync(pdf, "contract.pdf");
document = await client.Documents.WaitUntilReadyAsync(document.Id);

// 3. Reuse an existing contact with the same email.
var signer = await client.Signers.FindByEmailAsync("john@example.com")
    ?? await client.Signers.CreateAsync(new CreateSignerRequest
{
    FullName = "John Doe",
    Email = "john@example.com",
});

// 4. Check the cost, then send the invitation.
var request = new CreateAssignmentRequest
{
    MaxTotalCredits = 0,
    Method = AssignmentMethods.Virtual,
    Message = "Please review and sign.",
    Signers =
    [
        new SignerRef
        {
            Id = signer.Id,
            VerificationMethod = SignerChannels.Email,
            NotificationMethods = [SignerChannels.Email],
        },
    ],
};
var estimate = await client.Assignments.EstimateCostAsync(document.Id, request);
if (!estimate.HasSufficientResources || estimate.TotalCredits > 0)
    throw new InvalidOperationException(estimate.BlockingReason ?? "Credit ceiling exceeded.");
var assignment = await client.Assignments.CreateAsync(document.Id, request);

// 5. Wait for signing to finish, then download the certified PDF.
using var deadline = new CancellationTokenSource(TimeSpan.FromHours(1));
DocumentDetails completed;
do
{
    await Task.Delay(TimeSpan.FromSeconds(10), deadline.Token);
    completed = await client.Documents.GetAsync(document.Id, deadline.Token);
    if (completed.Status is "failed" or "expired" or "rejected_by_user" or "rejected_by_signer")
        throw new InvalidOperationException(completed.Status);
}
while (!string.Equals(completed.Status, "certificated", StringComparison.OrdinalIgnoreCase));

var certified = await client.Documents.DownloadAsync(document.Id);
await File.WriteAllBytesAsync("contract-signed.pdf", certified);
```

Polling is shown for clarity. In production, subscribe to the `document_ready` [webhook](#webhooks)
instead of polling.

Steps 1 through 4 collapse into a single call when you do not need to inspect the intermediate
results:

```csharp
await using var pdf = File.OpenRead("contract.pdf");
var result = await client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
{
    FileStream = pdf,
    FileName = "contract.pdf",
    Message = "Please review and sign.",
    Signers =
    [
        new UploadAndRequestSignaturesSigner
        {
            FullName = "John Doe",
            Email = "john@example.com",
            VerificationMethod = SignerChannels.Email,
            NotificationMethods = [SignerChannels.Email],
        },
    ],
});

// result.Document, result.Assignment, result.SignerIds
```

The helper resolves every signer before it uploads. A signer with an e-mail reuses the workspace
contact that already has that e-mail, because the API refuses a second contact with the same
address; when the supplied name, WhatsApp number or CPF/CNPJ differs from the stored contact, the
helper throws `ValidationException` and uploads nothing. Update the contact with
`Signers.UpdateAsync` first when its details change. The helper is deliberately **not**
transactional, because the API has no transaction spanning these calls. If a later request fails,
the resources already created remain for you to inspect or clean up.

### Two assignment methods

| Method | What it does | Requires |
|---|---|---|
| `AssignmentMethods.Virtual` | Signers are notified and sign remotely, at their convenience | Document in `uploaded`, `metadata_processing`, or `metadata_ready` |
| `AssignmentMethods.Collect` | Field values are collected in-session against explicit page and field placements | Document in `metadata_ready`, plus `Entries` |

`DigitalCertificate` requires `AssignmentMethods.Virtual`: the certificate flow completes the
virtual item and does not submit field values. `Assignments.CreateAsync` and `EstimateCostAsync`
reject every other method before transport with `ValidationException.Code` set to
`digital_certificate_requires_virtual`. A template with any placed field produces a `collect`
assignment, so do not use `DigitalCertificate` for that template's signers.

Each collect field needs a page, signer, field ID and display settings. An immediate request can
omit `Signers` to infer contacts from fields. Give every listed signer a field. Estimates and scheduled sends require explicit signers.
Set either `ExpiresAt` (ISO date or date-time) or `ExpiresAtUnixSeconds` (zero for no expiration).
A date alone ends at 23:59 UTC. The latest allowed expiration is 2106-02-07T06:28:15Z.

```csharp
var collect = await client.Assignments.CreateAsync(document.Id, new CreateAssignmentRequest
{
    Method = AssignmentMethods.Collect,
    Signers = [new SignerRef { Id = signer.Id }],
    Entries =
    [
        new AssignmentEntry
        {
            PageId = document.Pages[0].Id,
            Fields =
            [
                new AssignmentEntryField
                {
                    SignerId = signer.Id,
                    FieldId = fieldId,
                    DisplaySettings = new DisplaySettings
                    {
                        Left = 100, Top = 640, Width = 220, Height = 40, FontSize = 12,
                    },
                },
            ],
        },
    ],
});
```

`AssignmentEntryField.FieldName` renames a field on this document only (up to 255 characters) and
`FieldRequired` overrides whether it must be filled. `AssignmentItem.Field` then carries the name and
required flag the document was sent with. Signature, initials and signature-date fields ignore both.
Envelope documents accept the same two properties.

When the signers do not exist yet, `UploadAndRequestSignaturesAsync` exposes `EntriesFactory`,
which receives their IDs after contact resolution. The helper validates the resulting fields before upload
and requires every field to belong to a listed signer. The callback runs before the upload, so it cannot read
the new document's page IDs: when you need them, upload, wait, place the fields and call `Assignments.CreateAsync`.

```csharp
EntriesFactory = signerIds =>
[
    new AssignmentEntry
    {
        PageId = pageId,
        Fields = [new AssignmentEntryField
        {
            SignerId = signerIds[0], FieldId = fieldId,
            DisplaySettings = new() { Left = 100, Top = 640, Width = 220, Height = 40, FontSize = 12 },
        }],
    },
],
```

### Previewing cost

Assignments consume plan documents and notification credits. Every committing call has a matching
estimate that charges nothing:

```csharp
var estimate = await client.Assignments.EstimateCostAsync(document.Id, request);

if (!estimate.HasSufficientResources)
    throw new InvalidOperationException(estimate.BlockingReason);

var balance = estimate.AvailableCreditBalance?.ToString() ?? "unlimited";
Console.WriteLine($"{estimate.TotalCredits} credits, {balance} available");
```

`Documents.EstimateCostFromTemplateAsync` and `Assignments.EstimateResendCostAsync` do the same for
the template and resend flows. `Envelopes.EstimateCostAsync` prices a multi-document envelope.
`AvailableDocumentBalance` and `AvailableCreditBalance` distinguish unlimited (`null`) from zero.
Reminder estimates have their own shape: read `Total` and `HasSufficientCredits`. A free workspace
that exceeds its signer limit receives 403 `FreePlanSignerLimit`; free plans also have a daily signer e-mail allowance
(429 `FreePlanEmailLimit`, with `Retry-After`); estimates do not check the e-mail allowance.
Set `MaxTotalCredits` on assignment, template, envelope, or upload-helper requests to the approved
nonnegative ceiling; zero allows only operations costing no credits. A higher actual cost returns
409 `CreditCeilingExceeded` without creating or charging. Estimates ignore the ceiling and do not
reserve the quoted price. `Documents.EstimateCostFromTemplateWithOptionsAsync` also checks the signer
visibility options a template creation will use.

## Documents

```csharp
// Upload — PDF, DOC, DOCX or ODT, 25MB maximum; office formats become PDF.
await using var pdf = File.OpenRead("contract.pdf");
var document = await client.Documents.UploadAsync(pdf, "contract.pdf");

// Read
var details   = await client.Documents.GetAsync(document.Id);
var listing   = await client.Documents.ListAsync();
var matches   = await client.Documents.SearchAsync("contract", perPage: 20);
var statuses  = await client.Documents.ListStatusesAsync();
var timeline  = await client.Documents.ActivitiesAsync(document.Id);

// Rename — only before an assignment exists; the server normalizes the result.
var renamed = await client.Documents.RenameAsync(document.Id, "Contract 2026");

// Binary artifacts
var original  = await client.Documents.DownloadAsync(document.Id, DocumentArtifactNames.Original);
var pades     = await client.Documents.DownloadAsync(document.Id, DocumentArtifactNames.Pades);
var thumbnail = await client.Documents.ThumbnailAsync(document.Id);
var pageImage = await client.Documents.DownloadPageAsync(document.Id, details.Pages[0].Id);

// Public verification by signature hash or the document's VerificationCode — no credentials needed.
var verification = await client.Documents.VerifyAsync(signatureHash);

// Cancel a document out for signature and keep it (status rejected_by_user; signers are told).
var cancelled = await client.Documents.CancelAsync(pendingDocumentId);

// Delete cancels a pending document first, then removes it.
await client.Documents.DeleteAsync(document.Id);

// Atomic cleanup: preserve the document and return 409 DocumentAssigned if it gained an assignment.
await client.Documents.DeleteIfUnassignedAsync(unassignedDocumentId);
```

`ListAsync` accepts `status`, `method`, `search`, `tags` (comma-separated tag IDs, matching
documents that carry all of them), `envelope_id`, `sort`, `page`, and `per-page`. `SearchAsync` hits
the compact search route, which omits the expanded `assignment` and `pages` that `ListAsync` returns.
Use `SearchWithOptionsAsync` for envelope filters. `GetExpandedAsync` includes `EnvelopeId` and
`Envelope` (ID and name).

`ThumbnailWithOptionsAsync(documentId, signed: true)` and
`DownloadPageWithOptionsAsync(documentId, pageId, signed: true)` render the certificated artifact
for a workspace caller. The document must be certificated; 503 with `Retry-After` means rendering
is pending or busy. The SDK does not retry it. Appended certificate pages have no original page IDs.
`GetAsSignerAsync`, `DownloadAsSignerAsync`, `ThumbnailAsSignerAsync`, and
`DownloadPageAsSignerAsync` require a nonblank signer access code and omit workspace credentials.
The signer download method allows the original only; certified copies use the sent-link flow below.
Public verification exposes `CompletedAt` (last signature), `CertificatedAt` (certificate creation),
and `VerifiedAt` (when verification ran) as distinct timestamps.

Three local helpers save round trips of your own:

```csharp
var ready    = await client.Documents.WaitUntilReadyAsync(document.Id, maxWait: TimeSpan.FromMinutes(2));
var signed   = await client.Documents.IsFullySignedAsync(document.Id);
var progress = await client.Documents.GetSigningProgressAsync(document.Id);

Console.WriteLine($"{progress.Signed}/{progress.Total} ({progress.Percentage}%)");
```

### Retention and availability

An owner on an eligible Pro or Enterprise plan can read `Accounts.GetDocumentRetentionAsync()`
and set `Accounts.SetDocumentRetentionAsync(period)`. Choose `P3M`, `P6M`, `P12M`, `P24M` or `P60M`.
This affects previously finished documents too. Passing null withdraws pending notices and stops
the workspace from hiding more documents. Documents already hidden remain scheduled for erasure.

- Check `Documents.GetRetentionAsync(documentId)` for `DeletesOn` (the announced hiding date)
  and `Kept`. Owners receive seven days' notice. `Documents.KeepAsync(documentId)` cancels the
  notice and permanently exempts that document. Tracked contracts and instruments are exempt.
- On any plan an owner can page through `Accounts.ListHiddenDocumentsAsync(page: 1, perPage: 20)`
  and call `Accounts.RestoreHiddenDocumentAsync(documentId)` before erasure starts. Restoration
  keeps the document in its team and exempts it. Erasure is due 30 days after hiding and pauses
  on an ineligible plan. Once it starts, restore and certified-copy routes return 410.
  `Documents.VerifyAsync(hash)` still reports authenticity, signature dates and `ErasedAt`.
- Pass `["expand"] = "awaiting_certification"` in the query to `Documents.SearchWithOptionsAsync`.
  `AwaitingCertification` distinguishes a fully signed document still in `pending_signature`.
  `Signing.ListDocumentsAsync` returns `IsReadable` for the current code. False means the signer
  needs to meet the document's verification requirements using its own link. True does not
  override signing order or closure. Both flags are nullable when the response omits them.

## Templates

`Templates.ListAsync` accepts `search`, comma-separated `status` and `tags` (all tag IDs must
match), `sort` (`name` or `updated_at` with optional `-` for descending order), `page` and `per-page`.
Statuses are New, Uploading, Uploaded, Processing, Ready and Failed. Read tag colors from
`Tag.Color`, and add `["expand"] = "default_document_tags"` to fill `DefaultDocumentTags`. Both template usage counts include only templates visible to the caller.
Pass `TemplateSigner.SignAs` for a role in both estimates and creation. Copy receivers ignore it.

A template is a reusable PDF with named roles and field placements. Instantiating one produces an
ordinary document.

```csharp
await using var file = File.OpenRead("nda.pdf");
var template = await client.Templates.CreateAsync(file, "nda.pdf", name: "Mutual NDA");

// Continue after the template_processed event.
var ready = await client.Templates.GetAsync(template.Id);
if (ready.Status != "Ready" || ready.Pages.Count == 0)
    throw new InvalidOperationException("The template is unavailable.");
var pageImage = await client.Templates.DownloadPageAsync(ready.Id, ready.Pages[0].Id);

var templates = await client.Templates.ListAsync(new Dictionary<string, string?>
{
    ["search"] = "nda",
    ["status"] = "Ready",
    ["sort"] = "-updated_at",
});

await client.Templates.UpdateAsync(template.Id, new UpdateTemplateRequest
{
    Name = "Mutual NDA v2",
    DocumentName = "mutual-nda-v2.pdf",
    Message = "Please review and sign.",
});

// This template has one Signer role and one Editor field configured in the app.
var role = ready.Roles.Single(r => r.AssignmentType == "Signer");
TemplateSigner[] roles = [new() { RoleId = role.Id, Id = signer.Id, SignAs = SignerCapacities.Party }];
var estimate = await client.Documents.EstimateCostFromTemplateAsync(template.Id, roles);
if (!estimate.HasSufficientResources || estimate.TotalCredits > 0)
    throw new InvalidOperationException(estimate.BlockingReason ?? "This send would cost credits.");
var fromTemplate = await client.Documents.CreateFromTemplateAsync(
    template.Id, roles,
    new CreateDocumentFromTemplateOptions
    {
        Name = "NDA — Acme",
        MaxTotalCredits = 0,
        ExpiresAt = DateTimeOffset.UtcNow.AddDays(7).ToString("O"),
        // Exactly one of Value (text), NumberValue or CheckboxValue = true per field.
        EditorFields = [new TemplateEditorField { FieldId = fieldId, Value = "Acme Inc." }],
    });

await client.Templates.DeleteAsync(template.Id);
```

The template display name is carried as the multipart file name, so `CreateAsync` appends `.pdf` to
`name` when needed rather than sending a second form field. `DocumentName` is the template's uploaded
file name; generated documents use `CreateDocumentFromTemplateOptions.Name`, or the template `Name`
when it is omitted. A signer address entered during signer confirmation is not reused by template
creation; the first matching role creates a separate workspace signer for that address.

## Signers

A signer is a workspace-level person record, reused across documents.

```csharp
var signer = await client.Signers.CreateAsync(new CreateSignerRequest
{
    FullName = "John Doe",
    Email = "john@example.com",
    WhatsAppPhoneNumber = "+5511999999999",   // E.164; normalized on save
});

var page   = await client.Signers.ListAsync(new Dictionary<string, string?> { ["search"] = "john" });
var one    = await client.Signers.GetAsync(signer.Id);
var byMail = await client.Signers.FindByEmailAsync("john@example.com");   // exact match, or null

await client.Signers.UpdateAsync(signer.Id, new UpdateSignerRequest { GovernmentId = "00000000000" });
await client.Signers.DeleteAsync(signer.Id);
```

`FindByEmailAsync` follows every result page and returns the first exact, case-insensitive match —
the server-side `search` is a fuzzy filter, so it alone is not enough. Contact e-mails are unique in
a workspace: creating a second contact with an existing e-mail answers 400, so look it up first.
An undeliverable e-mail answers 400 `InvalidEmail`. Email and WhatsApp number cannot be changed
while the signer has a verified channel on a document that is still in flight.

`UpdateSignerRequest` leaves null properties unchanged. Set `ClearEmail`, `ClearGovernmentId` or
`ClearWhatsAppPhoneNumber` to erase a stored value. When you replace an e-mail or WhatsApp number,
`CancelPreviousLinks = true` stops the no-code signing links already sent to the old one
(`DigitalCertificate` and `IdDocumentFaceMatchBasic` verification). Nothing is sent, so call
`Assignments.ResendNotificationAsync` to deliver the new link.

## Assignments

```csharp
var assignments = await client.Assignments.ListAsync(new AssignmentListParams { PerPage = 50 });

// Set or clear the expiration.
await client.Assignments.ResetExpirationUnixSecondsAsync(
    documentId, assignmentId, DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds());
await client.Assignments.ResetExpirationAsync(documentId, assignmentId, null);

// Re-notify a single signer (estimate first — this can cost credits).
var resendCost = await client.Assignments.EstimateResendCostAsync(documentId, assignmentId, signerId);
var resend = await client.Assignments.ResendNotificationAsync(documentId, assignmentId, signerId);

// WhatsApp messages rendered for this assignment.
var messages = await client.Assignments.ListWhatsAppNotificationsAsync(documentId, assignmentId);
```

Assignments and `CreateDocumentFromTemplateOptions` accept either `ExpiresAt` (ISO 8601 date or
date-time) or `ExpiresAtUnixSeconds`. A date alone means 23:59 UTC. Choose a deadline at least one
hour ahead and no later than 2106-02-07T06:28:15Z. Reset with `ResetExpirationAsync` for text or
`ResetExpirationUnixSecondsAsync` for numbers. Null, empty text or zero clears the deadline.
After a 503 during reset, read the assignment. The new deadline may already be saved even if the
notification failed.

Per-signer options on `SignerRef` control how each person is verified and notified:

```csharp
new SignerRef
{
    Id = signer.Id,
    VerificationMethod = SignerChannels.Whatsapp,             // how identity is proven
    NotificationMethods = [SignerChannels.Whatsapp],          // exactly one; must match the verification
    Step = 1,                                                 // signing order; same step signs in parallel
}
```

A contact can sign in two capacities on one assignment. Send the exact same contact ID twice
with two distinct explicit `SignerRef.SignAs` values such as `SignerCapacities.Sign` and
`SignerCapacities.Witness`. Use matching verification, notifications, step and embedding settings.
Include both entries in the estimate so the API prices one contact. The signer receives one
invitation, verifies once and signs once. For collect, put `SignAs` on each of that contact’s
fields and give each capacity at least one field. Read both rows with
`Assignments.GetSignerCapacitiesAsync`. For envelopes use one `EnvelopeSignerRequest.SignAs`
per contact across all their documents, including later additions.

Each signer takes exactly one notification method; a second entry returns 400. `Email` verification
pairs with `Email` notification, `Whatsapp` with `Whatsapp`, and `DigitalCertificate` or
`IdDocumentFaceMatchBasic` with either.
Send one side and the API infers the other.

`Step` drives sequential signing: signers sharing a step are notified together, and the next step is
notified only once the previous one completes. `SignerChannels.Whatsapp` is paid-only and costs
extra credits. `SignerChannels.DigitalCertificate` and `SignerChannels.IdDocumentFaceMatchBasic`
are verification methods only.

Set `CreateAssignmentRequest.Reminder` to `ReminderCadences.Daily` or
`ReminderCadences.Weekly` for automatic weekday e-mail reminders, up to five per signer. They are
plan-gated and charged like manual e-mail reminders;
the signer can stop them through `StopRemindersAsync`, while manual reminders and the deadline notice
continue. The same property on `CreateEnvelopeRequest` applies once to the whole envelope.

### Signer privacy and signature images

Three creation-only options apply to assignments, scheduled sends, envelopes, templates and the upload helper:

- `HideSigners = true` hides the signers from each other in what they read, in their messages and in
  their certified copies. It needs a paid plan (403 on the free one) and refuses `DigitalCertificate` signers (400).
- `HideSignerCount = true` also hides how many there are. It requires `HideSigners`; the SDK rejects it
  alone before sending. Public verification then returns no `SignerCount` or `CompletedCount`.
- `RequireSignatureImage = true` lets a signer sign only once they have stored a signature image. A
  `virtual` request otherwise signs without one. Certificate signers never need it.

`Assignment.HideSigners` and `HideSignerCount` are true when set and null otherwise. The workspace
always reads every signer. Estimates check both visibility options and do not change the price.

```csharp
var privateRequest = new CreateAssignmentRequest
{
    Signers = [new SignerRef { Id = signer.Id }],
    HideSigners = true,
    RequireSignatureImage = true,
    MaxTotalCredits = 0,
    IdempotencyKey = "contract-2026-0042-send",
};
```

### Approvals and participant changes

On a paid plan, add distinct `AssignmentApprover` contacts to `CreateAssignmentRequest.Approvers`.
Use each contact's `Id` and optionally `VerificationMethod` (`Email` by default or `Whatsapp`).
Keep at least one signer. Every approver must approve before the first signing step starts.
Use the same request for estimation and creation. The upload helper and scheduled assignment
carry these options too. An approval is a review decision separate from signing in a capacity.

After verification, call `Signing.GetWorkflowAsync(signerAccessCode)`. For role `approver`,
record approval with `Signing.ApproveAsync(signerAccessCode, scrolledToEnd)` only after the
participant agrees. Set the flag only after reaching the end. To reject, call
`Signing.DeclineAsync` with the document, assignment, code and reason. Rejection stops the document.

With `AllowHandoff = true` on a paid assignment or envelope, a verified Email or Whatsapp
signer may transfer the eligible pending documents once. A null `SignerWorkflow.Handoff`
means transfer is unavailable. Otherwise use `SignerWorkflow.GetHandoffPreview()` to populate `SignerHandoffRequest`
with the ordered `DocumentIds`, `FullName`, `Reason` and the `Email` or `WhatsAppPhoneNumber`
required by the original channels. Call `Signing.HandoffAsync(signerAccessCode, request)`.
The original invitation prices apply and the old pending links expire. These participant
operations use only the access code.

For a sender-initiated replacement, call `Assignments.GetReplacementPreviewAsync(documentId, signerId)`.
Review its `Documents`, `Channels` and `Credits`. Send their exact order in
`ReplaceSignerRequest.DocumentIds`, the incoming contact in `SignerId`, a `Reason` and an optional
`MaxTotalCredits` (zero for free invitations only). Pass the outgoing ID as the second argument
of `Assignments.ReplaceSignerAsync(documentId, signerId, request)`. Existing signatures and
fields remain intact. `ReplaceSignerAsync` returns the API's empty JSON `data`, and
`PreviewReplacementAsync` returns the same preview as a `JsonElement`.
`DocumentDetails.CurrentSigner` also carries `Role` (`approver`) and `AllowHandoff` for the code in use.
Both transfer methods limit reasons to 255 characters. On a 409 reload the workflow or
replacement preview and ask the participant or sender to confirm the new scope.

## The signer-facing flow

An email entry in `SigningUrls` lets the recipient request the invitation again. It cannot open the
document. WhatsApp-only and embedded signers have a null URL. Read-only members may receive no entries.

Before verification, call `await client.Signers.SetLanguageAsync(signerAccessCode, "en-US")`
to save the signer's preferred language for this workspace. The response exposes the normalized
`Language` (`en` or `pt-BR`). Later signing pages and messages use it. `Signer.Language` and
`UserProfile.Language` are null until chosen. This signer call sends only the access code.

These endpoints belong to the person signing, not to your workspace. They authenticate with the
per-assignment **signer access code** carried in the signing link, and the SDK deliberately does
**not** attach your API key or bearer token to any of them.

Implement them when you host the signing experience yourself; skip the whole section if you let
Assinafy notify signers and host the signing page.

```csharp
// Use the contact details and terms acceptance confirmed by this signer.
var profile = await client.Signers.GetSelfAsync(signerAccessCode);
await client.Signers.ConfirmDataAsync(documentId, signerAccessCode, new ConfirmSignerDataRequest
{
    Email = profile.Email,
    HasAcceptedTerms = true,
});
await client.Signers.VerifyAsync(signerAccessCode, verificationCode);
var toSign = await client.Signing.GetWithOptionsAsync(signerAccessCode,
    new SigningDocumentParams { ExpandRequireScrollToEnd = true });

// This page supports a virtual request or a single text field.
async Task SubmitAsync(bool scrolledToEnd, string text)
{
    if (toSign.IsSignerAccessClosed == true || toSign.Assignment is null)
        throw new InvalidOperationException("Signing is unavailable.");
    if (toSign.RequireScrollToEnd == true && !scrolledToEnd)
        throw new InvalidOperationException("Scroll to the end of the document before signing.");

    List<SignAssignmentValue> values = [];
    if (toSign.Assignment.Method == AssignmentMethods.Collect)
    {
        var item = toSign.Assignment.Items.Single();
        values.Add(new SignAssignmentValue
        {
            ItemId = item.Id,
            FieldId = item.Field!.Id,
            PageId = item.Page!.Id,
            Value = text,
        });
    }
    await client.Signing.SignWithScrollAsync(toSign.Id, toSign.Assignment.Id, signerAccessCode,
        values, scrolledToEnd);
}
```

Call `SubmitAsync` when the signer submits the form. For documents without a scroll requirement,
`Signing.SignAsync` accepts the same values without a declaration. `Signing.SignWithResultAsync`
does the same and returns the updated `Assignment`. Repeating it after signing changes nothing.
Set `RequireScrollToEnd = true` at assignment creation, including scheduled assignments or
the upload helper. Request `ExpandRequireScrollToEnd` when reading the signing page. The flag
is absent for closed codes. When required, enable signing only after scrolling to the end and
use `Signing.SignWithScrollAsync` with `scrolledToEnd: true`. The same declaration applies to
every document in `SignMultipleWithScrollAsync` and to Web PKI completion through
`CompleteCertificateWithScrollAsync`. It records the page's declaration. Omitting it when
required returns `400 ScrollToEndRequired` and leaves the document unsigned.

Use `Signers.AcceptTermsAsync` for separate acceptance. Only call `Signers.StopRemindersAsync`
on request. If the signer declines, call `Signing.DeclineAsync` with their reason instead of signing.
Collect signing requires stored signature and initials images. Verify the one-time code before
loading the document. Handle `409 DocumentNotReady` with backoff and stop on `409 DocumentClosed`.

`ConfirmDataAsync` confirms contact details and accepted terms and returns no data. Set the
signer's name and CPF/CNPJ with workspace `Signers.CreateAsync` or `Signers.UpdateAsync` before
creating the assignment; `full_name` and `government_id` are not editable through confirmation.
`ConfirmDataWithResultAsync` performs confirmation followed by a separate profile read.

A signer with several pending documents can act on them in bulk, browse their own documents, and
download originals:

```csharp
await client.Signing.SignMultipleAsync(signerAccessCode, [documentId1, documentId2]);
await client.Signing.DeclineMultipleAsync(signerAccessCode, [documentId3], "Not applicable");

var current = await client.Signing.GetCurrentDocumentAsync(signerId, signerAccessCode);
var mine    = await client.Signing.ListDocumentsAsync(signerId, signerAccessCode,
                  new SignerDocumentListParams { PerPage = 25 });
var found   = await client.Signing.SearchDocumentsAsync(signerId, signerAccessCode,
                  new SignerDocumentListParams { Search = "nda" });
// With the workspace credential instead of an access code, use the explicit methods:
var theirs  = await client.Signing.ListDocumentsAsWorkspaceAsync(signerId);

var artifact = await client.Signing.DownloadOriginalAsync(
    signerId, documentId, signerAccessCode);
```

### Closed access and certified copies

Normal access ends thirty minutes after the signer finishes or the document closes. For an envelope,
this applies once every document assigned to that signer is done. After access closes, `Signing.GetAsync` returns a minimal document with
`IsSignerAccessClosed`, `CurrentSigner`, and `CertifiedCopy`. Ordinary signer actions return 410.
Use `Signing.GetWithOptionsAsync(code, new SigningDocumentParams { ExpandEnvelope = true, DocumentId = id })`
to select another envelope document; only documents assigned to that signer are visible.
`GetCurrentDocumentWithEnvelopeAsync` expands the current document's envelope, and
`SignerDocumentListParams.EnvelopeId` filters signer list/search results.

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

static async Task<CertifiedCopyStatus?> RequestCopyAsync(
    AssinafyClient client, string signerAccessCode, string documentId)
{
    var details = await client.Signing.GetAsync(signerAccessCode);
    if (details.CertifiedCopy is not { Available: true }) return details.CertifiedCopy;
    return await client.Signing.SendCertifiedCopyAsync(signerAccessCode, documentId);
}

static Task<byte[]> DownloadCopyAsync(AssinafyClient client, string receivedLinkToken) =>
    client.Signing.DownloadCertifiedCopyAsync(receivedLinkToken);
```

`SendCertifiedCopyAsync` also works after signer access closes and sends to the original signing
contact, even if the signer's profile has changed. Inspect `NotificationMethod`, `ResendsLeft`,
and the masked `SentTo` returned after delivery. Certified-copy tokens are bearer credentials:
never log them. Pass the 64 lowercase hexadecimal characters from the link to
`DownloadCertifiedCopyAsync(token, pades: true)` for the PAdES PDF. A missing artifact returns 404.
Completion-message links last seven days; links from send/resend requests last thirty minutes.
`ResendCertifiedCopyAsync(token)` can resend an expired signer's link. Email resends allow one
per two minutes and ten per 24 hours; WhatsApp allows one per signature request. Copy receivers
cannot request resends through this route (409). Unknown or expired downloads return a 302
expired-link response, surfaced as `ApiException` because SDK redirects are disabled.
The obsolete `DownloadPublicAsync` always receives a 302 redirect; use `DownloadOriginalAsync` or `DownloadCertifiedCopyAsync`.

### Digital-certificate signing

When an assignment's verification method is `DigitalCertificate`, signing is a two-step Web PKI
exchange instead of a field submission. It requires a `virtual` assignment; templates with placed
fields produce `collect` and are incompatible:

```csharp
// Set the workspace signer's CPF/CNPJ before creating this assignment.
// Confirm contact details and terms before Signing.GetAsync for certificate signers.
await client.Signers.ConfirmDataAsync(documentId, signerAccessCode, new ConfirmSignerDataRequest
{
    HasAcceptedTerms = true,
});
var toSignWithCertificate = await client.Signing.GetAsync(signerAccessCode);
var operation = await client.Signing.StartCertificateAsync(signerAccessCode);
// Send operation.Token to the browser to sign with the Web PKI extension.
```

After the browser returns `signedToken`, complete the operation:

```csharp
var result = await client.Signing.CompleteCertificateAsync(signerAccessCode, signedToken);
Console.WriteLine(result.SignerName);
```

Both routes are production-only deployed extensions: the sandbox does not expose them and they are
absent from the published OpenAPI document. They require a real production certificate assignment
and a browser-signed Web PKI token.
`Signing.GetAsync` rejects certificate signers before data confirmation and terms
acceptance; its `hasAcceptedTerms` parameter cannot replace those steps. Download `pades` after
completion to receive the qualified PAdES signature. The certificate holder must match the
CPF/CNPJ already stored on the workspace signer; confirmation cannot change that identity.

### Identity document and face-match verification

Requires the account's **ID Document + Face Match** feature and a valid CPF in the signer's
`GovernmentId`. Create the signer with that CPF, then set `SignerChannels.IdDocumentFaceMatchBasic`
on `SignerRef` or `TemplateSigner`, paired with exactly one `Email` or `Whatsapp` notification.
`UploadAndRequestSignaturesAsync` also accepts `GovernmentId` per signer. Estimate costs first;
the fee charged per signer when the assignment is created is 1.5 credits on Free, 1 on Standard,
0.5 on Pro, and 0.25 on other plans and enterprise contracts, plus the notification.

Read `Signers.GetSelfAsync(...).VerificationMethod` to choose the signer flow. Biometrics uses
hosted capture instead of the OTP accepted by `Signers.VerifyAsync`:

```csharp
var state = await client.Signing.GetIdentityVerificationAsync(signerAccessCode);
if (state.CanStart)
{
    var session = await client.Signing.StartIdentityVerificationAsync(
        signerAccessCode, biometricConsentGrantedBySigner);
    var captureUrl = session.Url;
}
```

Consent must come from the signer's explicit action. Open the complete URL in the browser,
including its `#t=` fragment; never log it or persist it in browser storage. Query the state again
after the signer returns. `CanStart` permits only a missing or `Expired` session; `Pending`,
`InReview`, `Approved`, `Declined`, and `Abandoned` cannot restart. Restarting an `Expired` session
adds no charge. `Declined` or `Abandoned` requires a new document and assignment. Resending the
notification preserves a live session.

`InReview` still allows the signer to view, confirm data, accept terms, and sign. The account
decides the review, and certification waits for every approval. Evidence images are available
only while the review is open; handle their sensitive bytes without caching or logging:

```csharp
var review = await client.Assignments.GetIdentityReviewAsync(documentId, assignmentId, signerId);
if (review.Status == "InReview" && review.Images.Count > 0)
{
    var evidence = await client.Assignments.DownloadIdentityReviewImageAsync(
        documentId, assignmentId, signerId, review.Images[0]);
}

// Execute only after the reviewer's decision: "Approved" or "Rejected".
var decided = await client.Assignments.DecideIdentityReviewAsync(
    documentId, assignmentId, signerId,
    new DecideIdentityReviewRequest { Decision = reviewerDecision, Note = reviewerNote });
```

The private note accepts up to 2000 characters. Rejection cancels the document as `rejected_by_user`
and notifies signers and copy receivers. Decisions are also sent to the provider. Subscribe to
`signer_identity_verified`, `signer_identity_verification_failed`, `signer_identity_review_required`,
`signer_identity_review_approved`, and `signer_identity_review_rejected` to follow the flow.
Full payloads: [verification and review](docs/API.md#schema-signeridentityreview).

## Signature images

A signer's drawn signature and initials, stored for reuse across documents.

```csharp
await using var png = File.OpenRead("signature.png");
await client.Signatures.UploadAsync(
    png,
    signerAccessCode,
    reuse: true,                              // allow reuse in future signing processes
    type: SignatureImageTypes.Signature);     // or SignatureImageTypes.Initial

var image = await client.Signatures.DownloadAsync(signerAccessCode, SignatureImageTypes.Signature);
```

`Signer.HasSignature`, `HasInitial`, and `IsSignatureReusable` (returned by `GetSelfAsync`) tell you
whether a stored image exists and whether the signer agreed to reuse it. When
`IsSignatureReusable` is `false`, do not pre-render the stored image even if one exists. A completed
signature keeps the images stored when it completed, so a later upload changes only future signatures.

## Public documents

Unauthenticated lookups for a recipient who has a document link.

```csharp
var info = await client.PublicDocuments.GetAsync(documentId);   // Name, PageCount, CreatedBy
var sent = await client.PublicDocuments.SendTokenAsync(documentId, new SendDocumentTokenRequest
{
    Channel = SendDocumentTokenChannels.Email,
    Recipient = "signer@example.com",
});
```

`SendTokenAsync` resends the existing signature request to a signer who has not signed yet and whose
turn has come. The document must be pending signature. Email is the only channel, and the recipient
is required.

## Tags

Tags are unique per workspace, case-insensitively, and attach to documents.

```csharp
var tag = await client.Tags.CreateAsync(new CreateTagRequest { Name = "Contracts", Color = "3366FF" });
var tags = await client.Tags.ListAsync(search: "con");
var tagPage = await client.Tags.ListPageAsync(new Dictionary<string, string?>
{
    ["sort"] = "-name", ["page"] = "1", ["per-page"] = "50",
});
var usage = await client.Tags.ListExpandedAsync(
    "in_use,documents_count,templates_count,default_for_templates_count", search: "con");

await client.Tags.UpdateAsync(tag.Id, new UpdateTagRequest { Color = "FF6600" });
await client.Tags.UpdateAsync(tag.Id, new UpdateTagRequest { ClearColor = true });

// Both take tag names, not IDs, and create the missing ones.
// Attach keeps existing tags; set replaces the whole set (pass [] to clear).
var attached = await client.Tags.AddToDocumentAsync(documentId, [tag.Name]);
var replaced = await client.Tags.SetForDocumentAsync(documentId, [tag.Name, "Legal"]);
var onDoc    = await client.Tags.ListForDocumentAsync(documentId);
var counted  = await client.Tags.ListExpandedForDocumentAsync(documentId, "documents_count");

await client.Tags.RemoveFromDocumentAsync(documentId, tag.Id);
await client.Tags.DeleteAsync(tag.Id, force: true);   // force detaches everywhere first
```

Expanded tags expose `InUse`, `DocumentsCount`, `TemplatesCount` and `DefaultForTemplatesCount`.
Omitted fields remain null. `ListAsync` and `ListExpandedAsync` read every page. Asking for either of the first two requires visibility across all teams.

Creating a duplicate name returns `409`. Deleting a tag that is still attached returns `409` `TagInUse` unless
`force` is `true`. `DeleteWithResultAsync` and `RemoveFromDocumentWithResultAsync` are variants that
return the API's `{ deleted }` / `{ detached }` payload instead of nothing.

## Fields

Field definitions describe the typed inputs a signer fills in — with an optional regular expression
the platform validates against.

```csharp
var types = await client.Fields.ListTypesAsync();

var field = await client.Fields.CreateAsync(new CreateFieldDefinitionRequest
{
    Name = "Customer reference",
    Type = "text",
    Regex = "^[A-Z]{3}-[0-9]{4}$",
    IsRequired = true,
});

var fields = await client.Fields.ListAsync(new FieldListParams { IncludeStandard = true });

await client.Fields.UpdateAsync(field.Id, new UpdateFieldDefinitionRequest { IsActive = false });
await client.Fields.UpdateAsync(field.Id, new UpdateFieldDefinitionRequest { ClearRegex = true });

// Validate before submitting, on a signer's behalf (access code required) or as the account.
var check = await client.Fields.ValidateAsync(
    field.Id,
    new ValidateFieldValueRequest { Value = "ACM-1234" },
    signerAccessCode);

var checks = await client.Fields.ValidateMultipleAsWorkspaceAsync(
[
    new ValidateFieldValueItem { FieldId = field.Id, Value = "ACM-1234" },
]);

await client.Fields.DeleteAsync(field.Id);
```

Create a single-selection field with `Type = "choice"`, `Choices = ["Monthly", "Annual"]` and
`Display = "radio"` or `"menu"` (default). Supply 2–20 distinct Windows-1252 labels of up to
100 characters without surrounding spaces, control characters, angle brackets or HTML entities.
`IsRequired` and `IsActive` default to true. Inactive fields remain valid on existing documents.

`UpdateAsync` sends only supplied settings. Set `Display = "menu"` to restore the default.
Standard fields are fixed. Other predefined fields accept only `IsActive`. A placed field cannot
switch into or out of `choice` or `checkbox`. Deleting a field already used on a document fails.

Read choices from `AssignmentItem.Field.Choices`. Each item keeps its original options, even if the
definition changes. Submit exactly one property on `SignAssignmentValue` for each filled item.

| Field type | Property | JSON value |
|---|---|---|
| Text or choice | `Value` | String, matching the offered choice exactly |
| Checkbox | `CheckboxValue` | Boolean, always true when required |
| Number | `NumberValue` | JSON number |

For an empty optional item, supply only its item, page and field IDs. For validation, set
`Value = null` explicitly. Single and batch validation keep this required key.

## Contract lifecycle management

Contract tracking is separate from signing. Upload a document and wait for it to be ready, then
set its terms with `Contracts.SetAsync`. Reads need `documents:read`; writes need `documents:write`
and a plan with contract tracking. Reads remain available after the plan lapses.

```csharp
using Assinafy.Sdk.Models;

using var pdf = File.OpenRead("contract.pdf");
var uploaded = await client.Documents.UploadAsync(pdf, "contract.pdf");
var ready = await client.Documents.WaitUntilReadyAsync(uploaded.Id);
var terms = (DocumentContract)await client.Contracts.SetAsync(ready.Id,
    new Dictionary<string, object?>
    {
        ["status"] = "active",
        ["counterparty_name"] = "Example Company",
        ["value"] = 12000.50m,
        ["currency"] = "BRL",
        ["start_date"] = "2026-11-01",
        ["end_date"] = "2027-10-31",
        ["auto_renew"] = false,
        ["renewal_term_months"] = 12,
        ["notice_period_days"] = 30,
        ["metadata"] = new Dictionary<string, string> { ["crm_stage"] = "won" },
        ["external_references"] = new[]
        {
            new ContractExternalReference { System = "crm", Id = "deal-123" },
        },
    });

var page = await client.Contracts.ListAsync(new Dictionary<string, string?>
{
    ["status"] = "active,expired", ["ending_within_days"] = "30",
    ["expand"] = "document", ["sort"] = "-updated_at", ["per-page"] = "50",
});

// Send only changed attributes. Explicit null clears a term; omitted keys stay unchanged.
terms = (DocumentContract)await client.Contracts.SetAsync(ready.Id,
    new Dictionary<string, object?>
    {
        ["counterparty_name"] = null,
        ["updated_at"] = terms.UpdatedAt,
    });

terms = await client.Contracts.RenewAsync(ready.Id, new Dictionary<string, object?>
{
    ["term"] = terms.Term, ["updated_at"] = terms.UpdatedAt,
});
terms = await client.Contracts.TerminateAsync(ready.Id, new Dictionary<string, object?>
{
    ["reason"] = "Agreement ended", ["updated_at"] = terms.UpdatedAt,
});
```

Use API snake_case keys in write dictionaries so omitted attributes and explicit `null` stay
separate. `metadata` and `external_references` replace their entire collections. Dates use
`YYYY-MM-DD` on the Brasília calendar, monetary values use `decimal`, and a stale `updated_at`
returns 409 with `ContractChanged` in `ApiException.Details`. Validation errors retain their
`errors` array with field names and stable codes. Renewal must include the current `term` or a
later `end_date`; do not issue another renewal with freshly read values after an uncertain result
without first checking whether the original succeeded. The SDK never retries writes.

For a signed amendment, upload a separate instrument and call `SetAsync` on its ID with
`parent_document_id`, `relation_type` (`amendment`, `renewal`, or `termination`), and only the terms
it changes. Complete the normal signing flow on that instrument. Its delta applies in signing
order when certificated and the plan is eligible. `GetAsync` returns `DocumentContract` or
`DocumentContractAmendment`; inspect the runtime type. `GetRelatedAsync` returns the root terms
with all instruments. Pending amendments allow delta edits; null drops a delta key, and
`parent_document_id: null` unlinks the instrument. Applied amendments are read-only; inspect
`ApplyError` when a signed instrument is still pending.

Subscribe to `document_contract_updated`, `document_contract_renewal_notice`,
`document_contract_expiring`, `document_contract_expired`, `document_contract_renewed`,
`document_contract_terminated`, `document_contract_amendment_updated`, and
`document_contract_amended`. Deduplicate deliveries by `webhook-id`, then fetch current terms.
For missed events, page contracts by `-updated_at` and read document activities. The hourly run
handles notices, expiry and auto-renewal; it pauses while the plan is ineligible and catches up
when it returns. The four `Contract*` notification preferences control lifecycle emails.
For updates, expiration, renewal and termination, read `WebhookEvent.Payload` for the
`changes` map. Each changed field contains `from` and `to` values.

Full filters, limits, null semantics, request/response payloads and errors are in
[the API reference](docs/API.md#full-operation-request-and-response-payloads).

## Envelopes

An envelope sends up to twenty documents to up to twenty shared signers. Upload and wait for every
document to reach `metadata_ready`; none may already have an assignment. Create workspace signers
first, including CPF/CNPJ where verification needs it. Every signer must appear on at least one
document. Envelopes require the plan's Envelopes feature and do not support signing-order steps.

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

static async Task<DocumentEnvelope> SendEnvelopeAsync(
    AssinafyClient client, IReadOnlyList<string> readyDocumentIds, string signerId,
    string persistedRequestKey, decimal approvedCreditCeiling)
{
    var request = new CreateEnvelopeRequest
    {
        Name = "Agreement and attachments",
        Message = "Please review every document before signing.",
        Reminder = ReminderCadences.Weekly,
        Signers = [new EnvelopeSignerRequest
        {
            Id = signerId,
            VerificationMethod = SignerChannels.Email,
            NotificationMethods = [SignerChannels.Email],
        }],
        Documents = readyDocumentIds.Select(id => new EnvelopeDocumentRequest
        {
            Id = id,
            SignerIds = [signerId],
            Method = AssignmentMethods.Virtual,
        }).ToArray(),
        MaxTotalCredits = approvedCreditCeiling,
    };
    var estimate = await client.Envelopes.EstimateCostAsync(request);
    if (!estimate.HasSufficientResources || estimate.TotalCredits > approvedCreditCeiling)
        throw new InvalidOperationException(estimate.BlockingReason ?? "Credit ceiling exceeded.");
    return await client.Envelopes.CreateAsync(request, idempotencyKey: persistedRequestKey);
}
```

An envelope consumes one plan document; notification and biometric costs apply once per signer.
Certificate charges apply per document, and a certificate signer must be alone on each of their
virtual documents. Biometric verification is shared across the envelope. Estimates charge nothing
and ignore `MaxTotalCredits`; creation refuses a higher actual cost with 409 `CreditCeilingExceeded`
without creating or charging anything.

Automatic reminders use the envelope's single cadence for every pending e-mail signer. A document
added later inherits it, and one signer opt-out stops automatic reminders for the whole envelope.

Persist a unique idempotency key for each intended creation before sending it. Reuse that exact
case-sensitive key after an uncertain response: a replay returns the original envelope regardless
of the new body. A still-running request returns 409 `IdempotencyKeyInUse`. Keys are workspace-scoped;
the SDK never retries automatically. A successful creation does not guarantee notification delivery:
inspect each document assignment's signer `NotificationHistory` and resend when appropriate.

Read `Envelopes.ListAsync` with `search`, `status` (`open` or `closed`), `page`, and `per-page`;
`GetAsync` returns documents in envelope order. The following optional edits are independent actions:

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

static Task<DocumentEnvelope> AppendAsync(
    AssinafyClient client, string envelopeId, string readyDocumentId, string existingSignerId) =>
    client.Envelopes.AddDocumentAsync(envelopeId, new EnvelopeDocumentRequest
    {
        Id = readyDocumentId,
        SignerIds = [existingSignerId],
        Method = AssignmentMethods.Virtual,
    }, maxTotalCredits: 0);

static Task<DocumentEnvelope> ReorderAsync(
    AssinafyClient client, string envelopeId, IReadOnlyList<string> allDocumentIdsInOrder) =>
    client.Envelopes.UpdateAsync(envelopeId, new Dictionary<string, object?>
    {
        ["document_ids"] = allDocumentIdsInOrder,
        ["message"] = null,
    });

static Task<DocumentEnvelope> RemoveAsync(
    AssinafyClient client, string envelopeId, string openDocumentId) =>
    client.Envelopes.RemoveDocumentAsync(envelopeId, openDocumentId);

static Task<byte[]> DownloadEnvelopeAsync(AssinafyClient client, string envelopeId) =>
    client.Envelopes.DownloadAsync(envelopeId, DocumentArtifactNames.Certificated);

static Task<IReadOnlyList<EnvelopeCancellationResult>> CancelEnvelopeAsync(
    AssinafyClient client, string envelopeId) => client.Envelopes.CancelAsync(envelopeId);

static Task DeleteClosedEnvelopeAsync(AssinafyClient client, string envelopeId) =>
    client.Envelopes.DeleteAsync(envelopeId);
```

Adding requires an open envelope and existing envelope signers; it sends updated invitations and
charges only new certificate signatures. Reordering must include every document exactly once and
sends no notification; `name` and `message` may also change, including after closure. Removing an
open document cancels it and notifies its parties; old invitations still reach remaining documents.
`ActivitiesAsync` pages events from current and removed documents, excluding deleted documents.
`ResendNotificationAsync(envelopeId, signerId)` sends one reminder covering that signer's pending
documents, charging paid channels once.

Downloads are ZIP bytes in envelope order. Signed artifacts include only certificated documents;
`pades` includes only documents that have it, and no matching artifact returns 404. Cancellation
returns each document's status and `Cancelled` flag; closed or certifying documents stay unchanged.
Delete only after all documents close (otherwise 409 `EnvelopeOpen`). Deleting an envelope leaves
the documents and certificates intact and removes its idempotency-key lookup.

## Embedded signing

Embedded signing requires the Embed feature and Email or Whatsapp verification. Register each exact
application origin once through `Embed.AddOriginAsync("https://example.com")`; list, update, and
remove registrations through `ListOriginsAsync`, `UpdateOriginAsync`, and `DeleteOriginAsync`.
Origins cannot contain paths, queries, fragments, user information, or wildcards. HTTPS is required,
except HTTP for localhost or 127.0.0.1 development. A workspace allows ten origins; duplicate origins
return 400. Creating sessions needs the credential of a workspace owner or organizer (403 otherwise). Origin management is unavailable to third-party OAuth applications.

Set `Embedded = true` on the assignment `SignerRef`, template `TemplateSigner`, or
`EnvelopeSignerRequest`. The returned `SigningUrl` has `Embedded = true` and a null `Url`.
Create a session for each opening after your backend verifies that its authenticated application
user is authorized to act as that signer:

```csharp
using Assinafy.Sdk;

static async Task<string> CreateSigningFrameAsync(
    AssinafyClient client, string documentId, string assignmentId, string authorizedSignerId)
{
    var session = await client.Embed.CreateSessionAsync(documentId, assignmentId, authorizedSignerId);
    return session.Url;
}
```

Return this URL only to that user's page and set it as the iframe `src` on a registered origin.
Each URL is single-use and expires after five minutes: mint a new one for another opening, and never
log or persist it in browser storage. The Assinafy iframe performs the token exchange and enforces
the allowed parent origin; `ExchangeSessionAsync` implements that page protocol. An exchange consumes
the token even when signing is not ready (409). Session creation allows thirty sessions per hour
for each signer of an assignment (429, wait `ApiException.RetryAfter`), and returns 409 when the assignment is unavailable, pending, completed, or lacks
registered origins. Keep API credentials and signer access codes out of the embedding application page.

## Scheduled sends, watchers and delivery status

[docs/API.md](docs/API.md) contains every request, response and error for these operations; the
allowed `sign_as` values are the `SignerCapacities` constants.

Upload and wait for the document, create or reuse its contacts, then estimate a normal assignment
or envelope before scheduling it. Creating a schedule requires an active paid plan or contract.
Otherwise the API returns `403 PlanRestricted`. Scheduling sends no invitation and charges nothing. The due
job checks every five minutes and repeats membership, plan, document and balance validation as
the scheduling member. A failed send charges nothing and emails that member, or the workspace
owners if the member has left.

```csharp
var request = new CreateAssignmentRequest
{
    Method = AssignmentMethods.Virtual,
    MaxTotalCredits = 0,
    Signers = [new SignerRef
    {
        Id = "signer-id", VerificationMethod = SignerChannels.Email,
        NotificationMethods = [SignerChannels.Email], SignAs = SignerCapacities.Witness,
    }],
};
var estimate = await client.Assignments.EstimateCostAsync("document-id", request);
if (!estimate.HasSufficientResources)
    throw new InvalidOperationException(estimate.BlockingReason);
var scheduled = await client.ScheduledSends.ScheduleAssignmentAsync(
    "document-id", request, DateTimeOffset.UtcNow.AddHours(3));
var page = await client.ScheduledSends.ListAsync(new Dictionary<string, string?>
{
    ["document_id"] = "document-id", ["per-page"] = "20",
});
await client.ScheduledSends.CancelAsync(scheduled.Id);
```

`ScheduleEnvelopeAsync` takes the same `CreateEnvelopeRequest` as `Envelopes.CreateAsync` plus a
`DateTimeOffset`. Send times must be one hour to ninety days ahead; any expiration must be at
least two hours after the scheduled time. A document can have only one pending/processing send.
Assignment and envelope reminder cadence is retained and starts when the scheduled send runs.
Schedule creation has no idempotency key, and the SDK rejects `CreateAssignmentRequest.IdempotencyKey` there. All scheduling routes require `documents:write` for OAuth. Listing also needs `documents:read`. `SendNowAsync` creates immediately with the normal costs and credit
ceiling; a refusal leaves the send pending. `CancelAsync` accepts only pending sends. Neither
operation is retried. `ScheduledSend.Status` is pending, processing, sent, cancelled or failed;
sent means assignment/envelope creation succeeded and invitations were queued.

For document or envelope activities, sort by `event` or `-event` for event names and by `id` or
`-id` for chronological order. The default is newest first.

Set `SignerRef.SignAs` when creating an assignment (also accepted by the upload helper). The
capacity is fixed at creation and defaults to `Sign`; it records the sender's statement on the
certificate page without verifying authority. Use `EnvelopeSignerRequest.SignAs` per envelope contact and `TemplateSigner.SignAs` per role.

```csharp
var capacities = await client.Assignments.GetSignerCapacitiesAsync("document-id");
await client.Documents.SetWatchersAsync("document-id", ["watcher-contact-id"]);
var watchers = await client.Documents.ListWatchersAsync("document-id");
await client.Documents.SetWatchersAsync("document-id", []); // Clear the list.
var delivery = await client.Assignments.GetNotificationHistoryAsync("document-id");
var reminder = await client.Envelopes.EstimateResendCostAsync("envelope-id", "signer-id");
```

Watchers are up to ten existing workspace contacts with email. They receive end-of-document
notifications without a signing link or file. Set the list before closing the document; deleted
contacts are omitted from reads. Watcher routes accept API keys/user sessions, not third-party OAuth.
`SignerNotificationHistory.NotificationHistory` includes nullable `DeliveredAt` and `OpenedAt`
ISO timestamps. Email records its first delivery/open/click; WhatsApp records the latest delivery/read.
Subscribe to `signature_request_delivered` and `signature_request_opened` for updates.
An open does not prove that someone read or signed. Envelope reminder estimates
charge each method once across the envelope and do not check whether a reminder can currently send.

## Webhooks

An account registers one webhook endpoint, or up to three on paid plans. Every active endpoint
subscribed to an event receives it, independently of the others. Prefer webhooks over polling.

```csharp
var eventTypes = await client.Webhooks.ListEventTypesAsync();

var endpoint = await client.Webhooks.CreateEndpointAsync(new CreateWebhookEndpointRequest
{
    Name = "ERP",
    Url = "https://example.com/webhooks/assinafy",
    Email = "ops@example.com",
    Events = ["document_ready", "signer_signed_document", "signer_rejected_document"],
    SigningEnabled = true,
});

// Store the secret returned at creation, including when using OAuth.
var secret = endpoint.Secret ?? throw new InvalidOperationException("Missing signing secret.");

var endpoints = await client.Webhooks.ListEndpointsAsync();          // oldest first
await client.Webhooks.UpdateEndpointAsync(endpoint.Id, new UpdateWebhookEndpointRequest
{
    Events = ["document_ready"],                                      // only sent fields change
});

// Existing secrets can be read with an API key. OAuth may rotate with webhooks:write.
var current = await client.Webhooks.GetEndpointSecretAsync(endpoint.Id);
var rotated = await client.Webhooks.RotateEndpointSecretWithOptionsAsync(
    endpoint.Id, keepPrevious: true);
// Atomically store rotated.Secret in the receiver before PreviousSecretExpiresAt.
var testDelivery = await client.Webhooks.TestEndpointAsync(endpoint.Id);

// Delivery history (optionally for one endpoint) and replay to that entry's endpoint.
// An owner can read each entry's event with Payload?.Deserialize<WebhookEvent>().
var history = await client.Webhooks.ListDispatchesAsync(new ListDispatchesParams
{
    EndpointId = endpoint.Id,
    Delivered = false,
    From = DateTimeOffset.UtcNow.AddDays(-7).ToUnixTimeSeconds(),
    Sort = "-created_at",
    PerPage = 50,
});

foreach (var failed in history.Data)
    await client.Webhooks.RetryDispatchAsync(failed.Id);

await client.Webhooks.DeleteEndpointAsync(endpoint.Id);               // frees the slot
```

Creating an endpoint past the plan's limit returns 403, and each endpoint needs a distinct URL (400).
`GetAsync`, `UpdateSubscriptionAsync`, and `InactivateAsync` act on the account's oldest endpoint;
`UpdateSubscriptionAsync` creates it when the account has none.

`Secret` is returned once when creating a signed endpoint or enabling signing on an existing one.
Store it securely. OAuth applications cannot read the existing secret, but can obtain a replacement
with rotation and `webhooks:write`. `RotateEndpointSecretAsync` invalidates the old secret
immediately. `RotateEndpointSecretWithOptionsAsync(id, keepPrevious: true)` retains it for 24 hours
and signs each delivery with both keys until `PreviousSecretExpiresAt`. Atomically store the new
secret in your receiver before that deadline; another rotation replaces the retained key.
API-key integrations can also use `GetEndpointSecretAsync`.

`TestEndpointAsync` delivers a signed `webhook_test` even to inactive or paused endpoints, with a
ten-second deadline and a limit of ten tests per user per ten minutes. It returns a dispatch with
`Kind = "manual"` and nullable `DurationMs`. It does not resume delivery or change pause counters.
The test event has null `payload` and `origin`, cannot be subscribed to, and is absent from the event
catalog. Handle it in the receiver without treating it as a document lifecycle event.
Use `ListEndpointsByUrlAsync(url)` or `DeleteEndpointByUrlAsync(url)` to find or remove an endpoint
by its exact registered address.

### Receiving and verifying deliveries

Each delivery is a `POST` with `webhook-id`, `webhook-timestamp`, and — when signing is enabled —
`webhook-signature` headers, following [Standard Webhooks](https://www.standardwebhooks.com).
Verify the signature against the **raw** body, then deserialize it into `WebhookEvent`:

```csharp
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Webhooks;
using System.Text.Json;

app.MapPost("/webhooks/assinafy", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var rawBody = await reader.ReadToEndAsync();

    if (!WebhookSignature.Verify(
            webhookSecret,                                   // "whsec_…" stored at creation or rotation
            request.Headers["webhook-id"],
            request.Headers["webhook-timestamp"],
            request.Headers["webhook-signature"],
            rawBody))
        return Results.Unauthorized();

    var evt = JsonSerializer.Deserialize<WebhookEvent>(rawBody)!;
    // Deduplicate on the webhook-id header; it is identical on every attempt to the same endpoint.
    if (evt.Event == "document_ready")
    {
        var documentId = evt.Object.GetProperty("id").GetString();
        // download the certificated artifact…
    }

    return Results.Ok();
});
```

`Verify` uses a constant-time comparison, accepts any of several space-separated `v1,` signatures,
and rejects timestamps more than five minutes from the local clock (pass `tolerance` to change it).
The body is `{ id, event, message, payload, origin, created_at, subject, object, account_id }`, not
the REST envelope. `origin` carries `ip` and `user-agent`, each possibly null, and for some events a
`location` with the keys that are known; it is personal data, so store only what you need. `subject` and `object` are polymorphic — read their `type` property — and carry
Unix-second timestamps. Answer with a `2xx` quickly: each event gets up to six attempts about ten
minutes apart, and ten consecutive failed deliveries pause the endpoint until one succeeds. An
object deleted before delivery retains its deletion-time fields with empty relationships; a deleted
subject contains only `type`. `assignment_created` and `document_metadata_ready` have no guaranteed
ordering. Skip a `webhook-id` you already processed and answer it with `2xx`: retries, including
`RetryDispatchAsync`, repeat the ID with a valid signature. Unknown fields are forward-compatible additions. The event catalog and delivery
contract are in [docs/API.md](docs/API.md#webhook-payloads).

## Teams and workspace identity

Use `Accounts.GetUsageAsync()` to read the subscription `Type` (`plan` or `custom_contract`) and
`Features` (ID, code and name). A plan without Teams rejects creation, membership additions and
filing under a team with `403 PlanRestricted`. Existing teams continue to restrict visibility.
Owners see all documents. A `team` filing is visible to the team's members, a `sender` filing
to its sender, and an unfiled document to the whole workspace. Hidden documents are absent from
lists and return 404 on direct reads.

```csharp
var teams = await client.Teams.ListAsync();
var legal = teams.Single(t => t.Name == "Legal");
await using var file = File.OpenRead("contract.pdf");
var uploaded = await client.Documents.UploadToTeamAsync(file, "contract.pdf", legal.Id);
var ready = await client.Documents.WaitUntilReadyAsync(uploaded.Id);
```

Move a template with `Templates.SetTeamAsync(templateId, teamId)` (`templates:write`). Every
team member sees the template, even with `sender` visibility. Future documents inherit its team.
An explicit `TeamId` must match that team. Existing documents stay in place. For a workspace-wide
template or the combined upload helper, set `TeamId` on the options before sending. Filing
at creation avoids an interval of workspace-wide access. Use `Documents.SetTeamAsync` to move a
standalone document or `Envelopes.SetTeamAsync` for an envelope and all its documents. Only owners
can clear the team with null. A scheduled send uses the scheduling member's own access.

Owners use `Teams.CreateAsync` and `UpdateAsync` with a `TeamRequest` (name up to 64 characters
and visibility), then `AddMembersAsync` or `RemoveMemberAsync` with workspace user IDs.
`MoveAsync` returns the counts in `Documents`, `Envelopes` and `Templates`. `DeleteAsync` refuses a nonempty team with 409.
`MoveAndDeleteAsync` moves the contents and deletes the team in one request. **A null destination
makes all moved documents, envelopes and templates visible to everyone in the workspace.**

With an owner's API key, `Teams.GetCredentialReachAsync` reads access for a member's existing
credentials. `UpdateCredentialReachAsync` takes `ApiKeyWorkspaceWide` and a map of grant IDs
to booleans in `OAuthGrants`. True grants access to every team, false restores the member's
own visibility, and omitted settings stay unchanged. These operations never issue credentials.
OAuth apps cannot access these settings and receive an empty credentials list when adding members.

Owners use `Accounts.GetIdentityAsync()` and `Accounts.UpdateIdentityAsync(request)` with an
API key. Before the first save, identity fields are null. Supply `Name`, `TaxpayerId` (CPF or
CNPJ), `PhoneNumber`, `Email` and an `Address` with `Line1`, `HouseNumber`, `Neighborhood` and
`PostalCode` on the first save. Later calls accept partial changes.

## Accounts and users

```csharp
var accounts = await client.Accounts.ListAsync();          // discover account IDs
var account  = await client.Accounts.GetAsync();
var theme    = await client.Accounts.GetThemeAsync();      // branding colors and logo URL

await client.Accounts.UpdateAsync(new UpdateAccountRequest
{
    Name = "Acme Legal",
    NotificationSenderType = AccountNotificationSenderTypes.Account,
    PrimaryColor = "3366FF",
    SecondaryColor = "112233",
});

await using var logo = File.OpenRead("logo.png");
await client.Accounts.UploadLogoAsync(logo, "logo.png");
var logoBytes = await client.Accounts.DownloadLogoAsync();
await client.Accounts.DeleteLogoAsync();

var user  = await client.Users.GetSelfAsync();
var prefs = await client.Users.GetNotificationPreferencesAsync();
await client.Users.UpdateNotificationPreferencesAsync(new UpdateNotificationPreferencesRequest
{
    DocumentCompleted = true,
    DocumentExpired = false,
    SignerEmailFailed = true,
    PlanLimitNear = true,
    PlanLimitReached = true,
});
```

`Users.GetSelfAsync` returns `IsMfaEnabled` and the user's `Accounts` when present. Use
`OAuth.GetUserInfoAsync` for OAuth. Reset brand colors to the defaults with
`UpdateAccountRequest.ClearPrimaryColor` and `ClearSecondaryColor`. An owner can set `UpdateAccountRequest.RequireMfa` with
`Accounts.UpdateAsync` to require two-factor authentication in Assinafy apps. Enable it on the
owner's account first to avoid `409 OwnerMfaRequired`. API keys and third-party OAuth tokens are
unaffected. Use `Accounts.UploadLogoWithResultAsync` to read `MimeType`, `Version` and `UpdatedAt`
from a logo upload.

`NotificationSenderType` decides whether signers see the individual user or the workspace as the
sender. Statistics are available per account and summed across every account the user belongs to:

```csharp
var monthly = await client.Accounts.GetStatsAsync(new DocumentStatsParams
{
    Granularity = DocumentStatsGranularities.Monthly,
});

var daily = await client.Users.GetStatsAsync(new DocumentStatsParams
{
    Granularity = DocumentStatsGranularities.Daily,
    Month = "2026-08",     // required for daily
});

foreach (var row in monthly)
    Console.WriteLine($"{row.Period}: {row.DocumentsSent} sent, {row.DocumentsCertified} certified");
```

### Usage, signing features, and notification preferences

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

static async Task ConfigureAlertsAsync(AssinafyClient client)
{
    var features = await client.Accounts.GetWithSigningFeaturesAsync();
    var usage = await client.Accounts.GetUsageAsync();
    var credits = usage.Balances.Credits.Balance?.ToString() ?? "unlimited";
    Console.WriteLine($"{usage.Plan}: {credits} credits available");

    var policy = await client.Accounts.GetNotificationPolicyAsync();
    if (policy.Editable)
        await client.Accounts.UpdateNotificationPolicyAsync(new UpdateNotificationPolicyRequest
        {
            Events = new Dictionary<string, bool> { ["DocumentCompleted"] = true },
            OwnersReceiveAll = true,
        });

    var push = await client.Users.GetPushPreferencesAsync();
    await client.Users.UpdatePushPreferencesAsync(
        new Dictionary<string, bool> { ["DocumentCompleted"] = true });
}
```

`Account.SigningFeatures` contains the feature flags available to the workspace. Usage exposes the
plan, next document renewal date, and document/credit balances, limits, and spending; null balances
mean unlimited. Usage, notification policy, and personal push preferences return 403 for third-party
OAuth applications regardless of scopes. Policy changes are owner-only; check `Editable` first.

`PlanLimitNear` and `PlanLimitReached` are personal email preferences for owners of Free workspaces.
They control monthly notices when usage approaches the document allowance and when it runs out.
Set them through `Users.UpdateNotificationPreferencesAsync`. Workspace policy and push events
exclude these notices.

Policy and preference updates merge only supplied keys, using the exact PascalCase event codes.
A policy event set to false disables it on every channel for the workspace, except the mandatory
identity-review email. `OwnersReceiveAll` extends owners' push alerts to other members' documents,
subject to their own preferences. Push preferences apply to the user across all workspaces,
independently of email preferences; unknown future keys are preserved when reading the map.

## Reference tables

**Document artifacts** (`DocumentArtifactNames`)

| Value | Contents |
|---|---|
| `original` | The PDF used for signing: uploaded PDF or converted DOC/DOCX/ODT |
| `certificated` | The signed and certificated PDF (default) |
| `certificate-page` | The standalone certificate page |
| `pades` | The signed PDF in PAdES format |
| `bundle` | ZIP containing the original PDF, signed PDF, certificate page, and PAdES file when available |

**Channels** (`SignerChannels`) — `Email` (free), `Whatsapp` (paid plans; cost depends on destination), `DigitalCertificate` (verification only; ICP-Brasil A1/A3 via Web PKI; estimate its cost plus notification), and `IdDocumentFaceMatchBasic` (verification only; identity document,
face match and liveness, account feature and valid CPF required; 1.5/1/0.5/0.25 credits per signer
on Free/Standard/Pro/other plans, plus notification).
Values are capitalized exactly as shown. Assignments and templates accept exactly
one notification channel per signer. Email verification requires Email notification, WhatsApp
verification requires WhatsApp notification, and DigitalCertificate or IdDocumentFaceMatchBasic
permits either. The API infers
an omitted side from the supplied side; with neither supplied, both default to Email. Multiple
channels or incompatible combinations return 400. Use the cost estimate for the exact configuration.


**Assignment methods** (`AssignmentMethods`) — `virtual`, `collect`.
`DigitalCertificate` signers require `virtual`; templates with placed fields produce `collect`.

**Automatic reminders** (`ReminderCadences`) — `daily`, `weekly`.

**Signature image types** (`SignatureImageTypes`) — `signature`, `initial`.

**Statistics granularity** (`DocumentStatsGranularities`) — `monthly`, `daily` (requires `Month`).

**Notification sender** (`AccountNotificationSenderTypes`) — `User`, `Account`.

**OAuth scopes** (`OAuthScopes`) — `documents:read`, `documents:write`, `templates:read`,
`templates:write`, `account:read`, `teams:read`, `teams:write`, `webhooks:write`, `openid`, `profile`, `email`, `offline_access`. See
[OAuth 2.1 for multi-workspace apps](#oauth-21-for-multi-workspace-apps).

Document status codes are not fixed constants; retrieve the live list, with each status's deletion
rule, from `Documents.ListStatusesAsync()`. The statuses `WaitUntilReadyAsync` treats as ready are
`metadata_ready`, `pending_signature`, `pending_identity_review`, `certificating`, and `certificated`.

## Testing

The regular suite runs on xUnit v3 over Microsoft.Testing.Platform against a stubbed HTTP transport,
on `net10.0`. Arguments after `--` are runner options:

```bash
dotnet test --solution Assinafy.Sdk.sln -- --filter-not-trait "Category=Live"
```

Without live-test credentials, a plain `dotnet test` skips the live tests. To run them, use a
sandbox account; they refuse any other base URL:

```bash
ASSINAFY_API_KEY=... \
ASSINAFY_ACCOUNT_ID=... \
ASSINAFY_BASE_URL=https://sandbox.assinafy.com.br/v1 \
dotnet test --project tests/Assinafy.Sdk.Tests/Assinafy.Sdk.Tests.csproj \
  --framework net10.0 -- --filter-trait "Category=Live"
```

`ASSINAFY_TEST_EMAIL_PRIMARY` and `ASSINAFY_TEST_EMAIL_SECONDARY` are optional overrides; without
them the suite uses reserved `example.com` addresses.

The sandbox suite does not exercise the production-only certificate routes. Local transport tests
cover their request construction, credential isolation, and response deserialization; the complete
flow needs a production certificate assignment and a browser-signed Web PKI token.

## Support matrix and versioning

| Target | .NET support | Ends |
|---|---|---|
| `net10.0` | LTS, active (also runs on .NET 11) | 2028-11-14 |

Version 3.0.0 removed the `net8.0` and `net9.0` targets after their end of support; applications
on those runtimes stay on 2.9.0.

The package has no NuGet dependencies, so it never constrains which `Microsoft.Extensions.*`
version your application resolves.

Versioning is semantic. .NET package validation runs at pack time, so a binary-breaking change
cannot ship in a patch. Methods kept only for older call sites are marked `[Obsolete]` with the
replacement named in the message.

**Upgrading from 2.x:** 3.0.0 requires .NET 10 and removes `AssinafyClient.Authentication` and the
`Users` two-factor methods; authenticate with an API key or an OAuth access token, and manage users
and API keys in the Assinafy web app. Members marked `[Obsolete]` still compile and name their
replacement.

**Upgrading from 1.x:** `services.AddAssinafy(...)` was removed along with the SDK's
`Microsoft.Extensions.*` dependencies. Replace it with the registration in
[Dependency injection](#dependency-injection) — roughly ten lines in your composition root, using
packages your ASP.NET Core app already references.

## Further reading

- **[docs/API.md](docs/API.md)** — the complete reference: every public SDK method with its full
  signature, and all 175 production operations with request and response payloads, error bodies,
  authentication, and the webhook contract.
- **[docs/openapi.json](docs/openapi.json)** — the checked-in production OpenAPI snapshot. CI
  verifies it still matches the live document on every run.
- **[CHANGELOG.md](CHANGELOG.md)** — release history.
- **[SECURITY.md](SECURITY.md)** — vulnerability reporting.
- **[LICENSE](LICENSE)** — MIT.
