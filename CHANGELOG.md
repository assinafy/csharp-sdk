# Changelog

## [3.7.0] - 2026-12-31

### Added

- `UpdateAccountRequest.ClearPrimaryColor` and `ClearSecondaryColor` reset the workspace brand colors.

### Changed

- `UploadAndRequestSignaturesAsync` rejects an unknown assignment method, and assignments with approvers but no
  listed signer are rejected, before any request is sent.
- `UploadAndRequestSignaturesAsync` requires the e-mail or WhatsApp number of each signer's channel before any
  request, and rejects collect fields owned by someone who is not a listed signer.
- `Documents.WaitUntilReadyAsync` waits for `Retry-After` when it is longer than the poll interval.
- `Embed.ExchangeSessionAsync` accepts any reported parent origin of up to 255 characters.
- The API reference covers the 1,000-tag limit per request, embedded session permissions and limits, request
  locations in events and the 409 response when a verification code no longer counts.

### Fixed

- `WhatsAppNotification.ToString()` no longer includes the message, which can carry a verification code.
- `WebhookEvent` deserializes the payloads returned by `Webhooks.ListDispatchesAsync`.
- `OAuthResource.BuildAuthorizationUrl` keeps the query of a custom authorization endpoint.
- A `Documents.WaitUntilReadyAsync` timeout no longer reports an error that later reads recovered from.
- `WebhookSignature.Verify` rejects negative tolerances shorter than one second.

## [3.6.0] - 2026-12-29

### Added

- Idempotency keys when creating accounts, contacts, tags, teams, fields and assignments, and for
  uploads through `Documents.UploadWithOptionsAsync`.
- `HideSigners`, `HideSignerCount` and `RequireSignatureImage` for assignments, scheduled sends, envelopes,
  templates and the upload helper.
- Per-document field names and required flags, and number and checkbox values for template editor fields.
- Clear a contact's e-mail, CPF/CNPJ or WhatsApp number, and cancel links sent to a replaced address.
- `Documents.EstimateCostFromTemplateWithOptionsAsync`, `Assignments.GetReplacementPreviewAsync`,
  `SignerWorkflow.GetHandoffPreview()` and `Signing.SignWithResultAsync`.
- `Tags.ListPageAsync` and `Tags.ListExpandedForDocumentAsync`, delivery-history sorting, tag filters when
  the workspace lists a signer's documents and default tags in template lists.
- Workspace brand colors, the `SignerEmailFailed` preference and the current signer's role.

### Changed

- `PublicDocuments.GetAsync` is the supported way to read a public document. `GetDetailsAsync` is obsolete
  because the endpoint returns only the name, page count and sender.
- Template estimates send each signer's step and embedding, so refusals appear before creation.
- `TemplateEditorField.Value`, `WebhookEndpoint.Url` and `WebhookDispatch.Event` are nullable.

### Fixed

- `Tags.ListAsync` and `Tags.ListExpandedAsync` return every tag in workspaces with more than one page.
- The documentation of `Tags.AddToDocumentAsync` and `Tags.SetForDocumentAsync` describes tag names, not IDs.

## [3.5.0] - 2026-12-22

### Added

- Request approvals before signing, read the participant's role and approve or hand off pending documents.
- Preview and replace a pending signer with an optional credit ceiling.
- Manage document retention, keep individual documents and restore hidden documents before erasure.
- Read signer access readiness, pending certification and erasure times, and configure plan usage emails.

### Fixed

- The upload helper validates fields returned by `EntriesFactory` before uploading the document.

## [3.4.0] - 2026-12-17

### Added

- File templates under teams, read their team IDs and get template counts from bulk moves.
- Require scrolling before signing and submit the declaration for single, batch and certificate signatures.
- Assign two capacities to one contact and set capacities on collected fields, template roles and envelope signers.
- Read workspace memberships, manage the member MFA policy and retrieve uploaded logo metadata.

### Fixed

- Assignment estimates preserve contact IDs, signing order and embedded settings for accurate pricing.
- OAuth revocation reports errors carried in a successful HTTP response.
- Requests reject a shared default `Idempotency-Key` to prevent reuse across operations.

## [3.3.0] - 2026-12-14

### Added

- Choice fields with menu or radio display, checkbox and numeric signing values, and empty optional items.
- Tag usage and counts through `Tags.ListExpandedAsync`, team and account identity resource types,
  and the current user's MFA status.
- Unix-second deadlines for documents created from templates and assignment expiration changes.

### Fixed

- Field creation honors `IsActive`. Updates send `Type` and `IsRequired` when supplied.
- Single and batch field validation preserve explicit null values.
- Signature requests reject unknown verification methods before sending.
- Signer lookup continues through large result sets when the response omits the page count.

## [3.2.0] - 2026-12-12

### Added

- Workspace teams, membership, credential visibility, team OAuth scopes and document and envelope filing.
- Workspace identity, subscription type and features, signer language selection and user language.
- Immediate collect assignments can infer signers from fields. Assignment expiration accepts Unix seconds.

### Fixed

- Assignment creation rejects duplicate signers, invalid signing order and missing collect placements.
- Signature requests reject incompatible verification, notification and embedding choices before sending.
- OAuth authorization and code exchange require an absolute HTTPS callback without a fragment.

## [3.1.0] - 2026-12-08

### Added

- Daily or weekly automatic reminders for assignment, envelope, scheduled-send, and upload-helper
  requests, plus signer opt-out with `Signers.StopRemindersAsync`.
- `Documents.DeleteIfUnassignedAsync` for atomic cleanup without cancelling a document that gained
  an assignment.
- Template uploaded-file renaming through `UpdateTemplateRequest.DocumentName`.

### Fixed

- Assignment copy recipients are sent with the `copy_receiver_ids` request key.
- Completed signatures retain the images captured at signing; later uploads apply only to future
  signatures.

## [3.0.1] - 2026-12-02

### Changed

- API reference and plan-limit guidance reflect the current document, account, scheduled-send,
  envelope, statistics, and webhook payloads.
- Legacy bypass statistics remain available for binary compatibility and are marked obsolete.

## [3.0.0] - 2026-11-30

### Removed

- The `net8.0` and `net9.0` targets. The package targets `net10.0` (.NET 10 LTS); .NET 8 and .NET 9
  reached end of support on 2026-11-10.
- `AssinafyClient.Authentication` with user login, password, two-factor, social-login and API-key
  methods, and the `Users` two-factor methods with their models. Authenticate with an API key or an
  OAuth access token; manage users and API keys in the Assinafy web app.

### Added

- `Documents.CancelAsync` cancels a document out for signature and keeps it.
- `ApiException.Code` exposes the API error code, such as `DocumentClosed` or `FreePlanEmailLimit`.
- `ScheduledSend.NextAttemptAt` and `SignerCapacities` constants for `SignAs`.

### Changed

- Scheduled sends, watchers, signer capacities, notification history and envelope reminder
  estimates are documented as production operations.
- `UploadAndRequestSignaturesAsync` resolves signers before uploading and reuses the workspace
  contact with the same e-mail; a differing name, WhatsApp number or CPF/CNPJ throws
  `ValidationException`.
- `Documents.WaitUntilReadyAsync` treats `certificating` as ready and names terminal statuses.
- `Signers.ConfirmDataAsync` sends only e-mail, WhatsApp number and terms acceptance; field
  definition writes send only the documented properties. Unused request members are obsolete.
- Credentials and idempotency keys must be visible ASCII; `FromConfig` rejects an API key together
  with a token; a supplied `HttpClient` must use exactly the configured base address.
- OAuth-route errors without an OAuth `error` keep the API message and details.
- JSON booleans read into string properties are `true`/`false`; envelope collect entries are
  validated before sending.
- Response members the API does not return, `Signers.VerifyEmailAsync` and
  `Signing.DownloadPublicAsync` are obsolete.

## [2.9.0] - 2026-11-24

### Added

- Scheduled assignments and envelopes, with listing, cancellation and immediate sending.
- Document watchers, signer capacities, delivery timestamps and envelope reminder estimates.
- Assignment signer capacities in creation, estimates and the upload helper.

### Fixed

- Accept DOC, DOCX and ODT uploads with their correct content types for server-side PDF conversion.

## [2.8.0] - 2026-11-11

### Added

- Multi-document envelopes with estimates, idempotent creation, document management, activities,
  cancellation, and ZIP downloads.
- Embedded signing origins and single-use sessions, plus embedded signer settings.
- Credit ceilings for assignments, templates, envelopes, and the upload helper; per-request
  idempotency keys for template documents and envelopes.
- Account usage and notification policies, user push preferences, document envelope expansion,
  signed page renders, and explicit signer-authenticated document reads.
- Certified-copy delivery and token downloads, signer branding, webhook test deliveries, and
  optional 24-hour signing-secret overlap.

### Fixed

- Accept empty signer-confirmation responses and preserve actual terms-acceptance data.
- Forward signer access codes on original downloads and retain unlimited estimate balances.
- Read envelope, certification, signer-access, and delivery-duration response fields.

### Documentation

- Document envelope, embedded signing, download-token, credit-ceiling, and notification flows.
- Keep the Portuguese package guide below 200 lines and provide complete HTTP payload references.

## [2.7.1] - 2026-11-02

### Fixed

- Reject webhook timestamps outside the replay window without overflowing on extreme signed values.
- Redact credentials, signing links, and one-time secrets from record string formatting.

### Documentation

- Clarify document-verification timestamps and webhook payloads for deleted subjects and objects.
- Keep the Portuguese package guide concise while retaining the complete signing and OAuth flows.

## [2.7.0] - 2026-10-28

### Added

- Contract lifecycle management: list and edit terms, link signed instruments, read contract
  families, renew safely, terminate, and preserve optimistic concurrency and explicit nulls.
- Contract notification preferences, document verification links, webhook pause and retry state,
  account webhook limits, and nullable resend credit balances.
- Template signer creation by email, assignment workspace/sort filters, document search sorting,
  and paginated activity queries.

### Fixed

- Read ISO-8601 WhatsApp notification timestamps while preserving the Unix-seconds property.
- Isolate Bearer authentication challenges and decode escaped authentication parameters.
- Keep invalid response charset failures within SDK exceptions and preserve structured contract
  validation and conflict details.

### Documentation

- Add the contract tracking flow and full contract/event payloads.
- Describe OAuth webhook-secret rotation and notification delivery recovery.

## [2.6.1] - 2026-10-19

### Fixed

- Reject non-virtual assignments with `DigitalCertificate` signers before creation or cost
  estimation, with the stable `ValidationException.Code` value
  `digital_certificate_requires_virtual`.
- Validate the same combination before `UploadAndRequestSignaturesAsync` uploads a document or
  creates signers.

### Documentation

- Clarify that digital-certificate signers require virtual assignments and cannot use templates
  with placed fields.
- Document current identity-document verification pricing by plan.

## [2.6.0] - 2026-10-16

### Added

- Identity-document, face-match, and liveness verification with `SignerChannels.IdDocumentFaceMatchBasic`,
  signer capture-session status and creation, and account review, evidence downloads, and decisions.
- `Signer.VerificationMethod` and `AssignmentSigner.IdentityVerificationStatus` for choosing the signing
  flow and tracking identity reviews; `WaitUntilReadyAsync` accepts `pending_identity_review`.
- `UploadAndRequestSignaturesSigner.GovernmentId` for certificate and biometric signing flows.
- Webhook endpoint lookup and deletion by exact URL with `ListEndpointsByUrlAsync` and
  `DeleteEndpointByUrlAsync`.

### Fixed

- Preserve the one-time `WebhookEndpoint.Secret` returned when creating a signed endpoint, including
  for OAuth applications that cannot retrieve it later.
- Reject inherited `Authorization`, `X-Api-Key`, and `Cookie` default headers on supplied HTTP clients
  before requests are sent.
- Reject webhook signing secrets that decode to an empty key.
- Report malformed logo and signature-image content types as `ValidationException` before transport.
- Preserve explicitly supplied empty notification arrays in assignment and template requests instead
  of omitting them and invoking the API's channel inference.

## [2.5.1] - 2026-10-11

### Added

- `ApiException.RateLimitLimit`, `RateLimitRemaining`, `RateLimitReset`, and `RetryAfter`, read
  from the `X-Rate-Limit-*` and `Retry-After` response headers (including `429` from
  `POST /v1/oauth/token`).
- `SigningResource.ListDocumentsAsWorkspaceAsync` and `SearchDocumentsAsWorkspaceAsync` list and
  search a workspace signer's documents with the client's API key or bearer token.
- `FieldResource.ValidateAsWorkspaceAsync` and `ValidateMultipleAsWorkspaceAsync` validate field
  values with the client's credentials.
- `SendDocumentTokenChannels.Email`.

### Changed

- `FieldResource.ValidateAsync` and `ValidateMultipleAsync` require a signer access code and throw
  `ValidationException` when it is null or blank, instead of sending the workspace credential. Use
  the new `AsWorkspace` methods to validate as the account.
- `PublicDocumentResource.SendTokenAsync(documentId, SendDocumentTokenRequest)` is no longer
  obsolete: it sends `{ "channel": "email", "recipient": … }` and returns the document, channel,
  and recipient. Email is the only channel.
- `AssignmentResource.ResetExpirationAsync` rejects a blank date; `null` still removes the
  expiration.

### Fixed

- `PublicDocumentResource.SendTokenAsync(documentId, email)` sends the required `channel` and
  `recipient` fields; the email address is now required.

## 2.5.0

### Added

- Multiple webhook endpoints (one per account, up to three on paid plans): `WebhookResource`
  `ListEndpointsAsync`, `GetEndpointAsync`, `CreateEndpointAsync`, `UpdateEndpointAsync`, and
  `DeleteEndpointAsync`, with `WebhookEndpoint`, `CreateWebhookEndpointRequest`, and
  `UpdateWebhookEndpointRequest`.
- Webhook signing: `GetEndpointSecretAsync` and `RotateEndpointSecretAsync` return a
  `WebhookEndpointSecret`, and `Assinafy.Sdk.Webhooks.WebhookSignature.Verify` checks the Standard
  Webhooks `webhook-signature` header with a constant-time comparison and a replay window.
- `WebhookEvent` for deserializing delivered webhook bodies.
- `ListDispatchesParams.EndpointId` and `WebhookDispatch.EndpointId` to filter and attribute
  deliveries per endpoint.
- Two-factor authentication: `AuthenticationResource.VerifyMfaAsync`, `AuthenticationResult.MfaToken`,
  and `UserResource` `ListMfaMethodsAsync`, `StartTotpEnrollmentAsync`, `ConfirmTotpEnrollmentAsync`,
  `RegenerateRecoveryCodesAsync`, and `DeleteMfaMethodAsync`.
- `CreateSignerRequest.GovernmentId` (CPF, or CNPJ that may be alphanumeric).

### Changed

- `WebhookResource.GetAsync`, `UpdateSubscriptionAsync`, and `InactivateAsync` act on the account's
  oldest webhook endpoint.

### Documentation

- Webhook endpoint management, signature verification, and two-factor login in both READMEs.
- Digital-certificate signatures cost 0.5 credits per signer.
- Each signer takes exactly one notification method.

## 2.4.0

### Added

- `OAuthResource.ExchangeSubjectTokenAsync` and `OAuthTokenExchangeRequest` for the RFC 8693
  grant restricted to provisioned internal-service clients; `OAuthTokenResult.IssuedTokenType`
  exposes the issued token type.

### Fixed

- Reject null nested assignment/template payload entries before sending requests.
- `UploadAndRequestSignaturesAsync` returns the ready document with its pages when waiting is enabled.
- Signer field validation sends only the signer access code and rejects blank access codes.
- Account deletion errors preserve top-level restrictions in `ApiException.Details`.
- Malformed OAuth token metadata, missing userinfo subjects, and non-success envelope statuses
  surface as `SerializationException`.
- The SDK transport disables cookies to isolate workspace and signer sessions.

### Documentation

- Describe the complete document lifecycle, signer verification, certificate signing, and OAuth
  callback handling in both READMEs.
- Include complete request/response schemas and shared error payloads in the API reference.

## 2.3.0

### Added

- `DocumentVerificationResult.AgreementCode`, the agreement code printed on the document's
  certificate.

### Changed

- `OAuthResource.RefreshTokenAsync` throws a `SerializationException` when a refresh response
  carries no new refresh token, or returns the one that was sent. Such a response cannot be stored
  safely, because the sent token may already be retired; ask the user to reconnect instead of
  resending it.

### Documentation

- The OAuth guide sends token and revoke calls through a client constructed without an
  `HttpClient`, whose transport no retry or hedging handler can reach, including one registered
  with `ConfigureHttpClientDefaults`. The resilience example retries safe methods only.
- After a failed refresh, the same refresh token is never sent again: continue only if another
  worker has saved a different one, otherwise ask the user to reconnect. Only failures that provably
  happened before the request was sent (DNS, a refused connection, the TLS handshake) are safe to
  retry.
- The refresh example builds a new client from the refreshed access token, since a client keeps the
  token it was built with, and the disconnect example revokes the refresh token read from storage
  immediately before the call.
- A connection expires only after 30 days without a refresh; every refresh returns a refresh token
  valid for a fresh 30 days.

## 2.2.2

### Changed

- The SDK's own HTTPS client now requires TLS 1.2 or newer; TLS 1.0 and 1.1 are refused.
  An `HttpClient` you supply keeps its own TLS settings.

## 2.2.1

### Fixed

- Unconfigured live tests skip in a plain `dotnet test` run.

## 2.2.0

### Added

- **OAuth 2.1 support**, for applications that act inside another user's workspace with that user's
  permission. `client.OAuth` covers the whole flow:

  ```csharp
  var pkce = OAuthResource.CreatePkcePair();
  var state = OAuthResource.CreateState();          // store both in the user's session

  var url = OAuthResource.BuildAuthorizationUrl(new OAuthAuthorizationRequest
  {
      ClientId = clientId,
      RedirectUri = "https://myapp.example.com/oauth/callback",
      Scopes = [OAuthScopes.DocumentsRead, OAuthScopes.WebhooksWrite, OAuthScopes.OfflineAccess],
      State = state,
      CodeChallenge = pkce.CodeChallenge,
  });

  var tokens = await client.OAuth.ExchangeCodeAsync(new OAuthCodeExchangeRequest
  {
      Code = code,
      RedirectUri = "https://myapp.example.com/oauth/callback",
      CodeVerifier = pkce.CodeVerifier,
      ClientId = clientId,
      ClientSecret = clientSecret,
  });
  ```

  `ExchangeCodeAsync`, `RefreshTokenAsync`, `RevokeAsync`, `GetUserInfoAsync`, and
  `GetProtectedResourceMetadataAsync` cover the four OAuth endpoints; `CreatePkcePair`,
  `CreateState`, and `BuildAuthorizationUrl` cover the browser leg. PKCE (S256) is generated from a
  cryptographic RNG, and a `code_verifier` outside the RFC 7636 grammar is rejected before the
  one-time authorization code is spent on it.

- `OAuthScopes` constants for the ten permissions an application can request.
- `OAuthException`, carrying the machine-readable `Error`, `ErrorDescription`, and `Scope`. It
  derives from `ApiException`, so existing `catch (ApiException)` blocks keep working. A `403`
  answering with `WWW-Authenticate: Bearer error="insufficient_scope"` now surfaces the missing
  scope through `OAuthException.Scope` on **every** endpoint, not just the OAuth ones, so "reconnect
  asking for this permission" is distinguishable from any other `403`.
- `OAuthTokenResult.GrantedScopes` and `HasScope`, for reading what the user actually approved
  rather than assuming the request was granted in full.

### Changed

- `ApiException` is no longer `sealed`, so `OAuthException` can derive from it. No member changed.
- The OAuth endpoints are read and written as flat JSON, per RFC 6749 §5.1/§5.2, OpenID Connect
  §5.3.2, and RFC 9728, rather than through this API's `{ status, message, data }` envelope.
- `SignerChannels` documents the verification/notification coupling rules and the current prices:
  `Email` is free, `Whatsapp` costs 0.45 credits per signer, and `DigitalCertificate` adds 2 credits
  on top of its notification.
## 2.1.0

### Fixed

- Assignment cost estimates require at least one signer and include the `signers` field for both
  assignment methods.

## 2.0.0

### Removed (breaking)

- `AssinafyServiceCollectionExtensions.AddAssinafy` and the SDK's
  `Microsoft.Extensions.DependencyInjection.Abstractions` and `Microsoft.Extensions.Http`
  dependencies. The package now has **no NuGet dependencies** and cannot constrain which
  `Microsoft.Extensions.*` version an application resolves.

  Register the client with the container packages your application already references:

  ```csharp
  builder.Services
      .AddHttpClient("Assinafy", http =>
      {
          http.BaseAddress = new Uri("https://api.assinafy.com.br/v1/");
          http.Timeout = TimeSpan.FromSeconds(30);
      })
      .ConfigurePrimaryHttpMessageHandler(AssinafyClient.CreatePrimaryHandler)
      .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

  builder.Services.AddSingleton(serviceProvider => new AssinafyClient(
      options,
      serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("Assinafy")));
  ```

  No other API changed.

### Added

- `AssinafyClient.CreatePrimaryHandler()` is now public. It returns the handler the SDK uses for
  its own transport — automatic redirects disabled, five-minute pooled connection lifetime — so a
  container-registered or caller-supplied `HttpClient` gets the same credential protection.

### Changed

- `Signing.DownloadAsync` is marked `[Obsolete]`, matching the other compatibility overloads. It
  ignores its `signerAccessCode` argument; use `Signing.DownloadPublicAsync`.
- The README is a complete integration guide: credentials and environments, client construction and
  lifetime, container registration, the response envelope, pagination, error handling, the signature
  lifecycle end to end, a section per resource, and reference tables.

## 1.3.2

### Added

- Template creation, update, deletion, and rendered-page downloads.
- Production ICP-Brasil certificate signing with `Signing.StartCertificateAsync` and
  `Signing.CompleteCertificateAsync`.
- `Signing.DownloadPublicAsync`, channel-neutral signer verification, and
  `EntriesFactory` support for collect assignments that use newly created signer IDs.

### Fixed

- Automatic redirects are disabled for SDK-owned transports, and base URLs are restricted to
  absolute HTTPS `/v1` endpoints so credentials cannot be forwarded to another host.
- Every user-controlled route segment is escaped and traversal values are rejected.
- Successful JSON responses now require a valid API envelope and the expected non-null payload.
- Document statistics preserve every current notification and verification counter while keeping
  the earlier email and WhatsApp property names as compatibility aliases.
- Upload limits use the stream's remaining bytes; unreadable or invalidly positioned streams and
  upload responses without IDs fail explicitly; signer email validation rejects whitespace-only values.
- Malformed credentials and request bodies that cannot be serialized are rejected before transport
  through the SDK exception hierarchy.
- `FindByEmailAsync` follows pagination even when response metadata is absent. `WaitUntilReadyAsync`
  retries transient `404`, `429`, and server errors and preserves the last failure on timeout.
- Webhook lookup propagates API errors.

### Build and documentation

- Builds and tests target `net8.0`, `net9.0`, and the current .NET 10 LTS SDK.
- Tests run on xUnit v3 with Microsoft.Testing.Platform and native Coverlet coverage collection.
- GitHub Actions use least-privilege permissions, immutable action revisions, environment-scoped
  secrets, short-lived NuGet credentials, provenance attestation, and package validation.
- The README, XML comments, SDK method reference, payload examples, and production OpenAPI
  snapshot cover the complete public surface.

## 1.3.1

- Added `net10.0`, the `Users` resource, account/user document statistics, notification
  preferences, typed field display settings, and stricter request/response models.
- Added package compatibility validation, deterministic documentation builds, the complete HTTP
  API reference, and the checked-in production OpenAPI snapshot.

## 1.3.0

### Added — endpoint coverage

- **New `Accounts` resource** covering all documented account endpoints:
  `ListAsync`, `GetAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync` (with `force`),
  `GetThemeAsync`, and logo `DownloadLogoAsync` / `UploadLogoAsync` / `DeleteLogoAsync`.
  Use `Accounts.ListAsync()` to discover the account ID that most other calls require.
- **`Assignments.ListAsync`** — `GET /assignments` (the account context is sent automatically
  via the `accountId` query parameter).
- **`Documents.RenameAsync`** — `PATCH /documents/{id}` (allowed before signing starts).
- **`Documents.SearchAsync`** — the compact `GET /accounts/{id}/documents/search` route.
- **`Signing.SearchDocumentsAsync`** — the compact `GET /signers/{id}/documents/search` route.
- **`Authentication.LinkSocialLoginAsync`** — `POST /auth/link-social-login` (bearer-token auth).

### Fixed — model fidelity (silent data loss)

- **`Signer.IsSignatureReusable`** added — `GET /signers/self` returns `is_signature_reusable`;
  when `false` a signer declined to reuse a saved signature, so clients must not pre-render it.
- **`Template.Tags` and `TemplateDetails.DefaultDocumentTags`** added — templates carry tag
  arrays that were previously discarded by the deserializer.
- **`AssignmentSigner.NotificationHistory`** is now a typed `IReadOnlyList<NotificationHistoryEntry>`
  (was an opaque `JsonElement`), so per-channel delivery history is directly usable.
- `DocumentPage`/`TemplatePage` `Height`/`Width` are now `int` (matching the spec and API) rather than `double`.

### Fixed — robustness & DX

- Non-JSON or malformed response bodies no longer escape as a raw `System.Text.Json.JsonException`.
  A new **`SerializationException`** (deriving from `AssinafyException`) wraps unparseable 2xx bodies;
  unsuccessful responses surface as `ApiException`, so `catch (AssinafyException)` covers all
  SDK-specific API, transport, serialization, and validation failures.
- **DI:** `AssinafyClientOptions.Timeout` is now honored on the `AddAssinafy` path (it was previously
  ignored because the factory-created `HttpClient` kept the 100s default).
- Added enum-value constant classes (`AssignmentMethods`, `SignerChannels`, `AccountNotificationSenderTypes`)
  and centralized the signer-access-code query construction (DRY).

### Documentation

- Every public type, member, method parameter, and exception now carries XML documentation.
  `CS1591` is enforced as an error (with `TreatWarningsAsErrors`), so the API reference stays complete.

### Build / CI

- Publish workflow now pushes to **NuGet.org** (gated on a `NUGET_API_KEY` secret) in addition to
  GitHub Packages, and attaches build-provenance attestation.
- CI gains a least-privilege `permissions` block and `concurrency` cancellation; a secret-gated
  nightly **live-integration** workflow was added; Dependabot keeps Actions and NuGet deps current.
- `LangVersion` pinned to `12.0` and symbols embedded (with SourceLink) for reproducible, debuggable builds.

## 1.2.1

### Removed / changed (read before upgrading)

- **Removed `Webhooks.DeleteAsync`.** `DELETE /webhooks/subscriptions` is not part of
  the API. Use `Webhooks.InactivateAsync()` (or `UpdateSubscriptionAsync`
  with `IsActive = false`) to stop deliveries.
- **Removed `Assignment.Expiration`.** The API only ever returns/accepts `expires_at`
  and ignores `expiration`. Read `Assignment.ExpiresAt` instead.
- **`AssignmentEntryField.DisplaySettings` is now `object?`** (was `JsonElement?`) so
  callers can pass an anonymous object such as `new { x = 100, y = 200 }`. Assigning a
  `JsonElement` still compiles; only reading the property directly into a `JsonElement`
  now needs an explicit cast.

### Fixed

- `Documents.GetSigningProgressAsync` and `IsFullySignedAsync` now
  fall back to the per-signer `completed` flags when an assignment carries no
  `summary`, instead of always reporting `0` signed / `0%`.
- **New — signing order:** `SignerRef` and `TemplateSigner` now expose `Step`,
  the documented signing-order step, so assignment-create and create-from-template
  can request sequential signing.
- **New:** `UploadAndRequestSignaturesAsync` accepts an assignment `Method` and
  per-signer `VerificationMethod` / `NotificationMethods` / `Step`, instead of
  hardcoding `virtual` with id-only signers.
- **Security / robustness:** authentication is attached per request rather than to
  the shared `HttpClient.DefaultRequestHeaders`, so a caller-supplied client is
  never mutated and stays safe to reuse/share. Supplying both `ApiKey` and `Token`
  now throws a `ValidationException` instead of silently preferring the key. The DI
  registration recycles connections via `SocketsHttpHandler.PooledConnectionLifetime`
  (the captured singleton client cannot rely on factory handler rotation).
- **Robustness:** `FindByEmailAsync` pages through all result pages (it previously
  scanned only the first 100 and could miss an exact match); `SignMultipleAsync` /
  `DeclineMultipleAsync` reject an empty document list; `WaitUntilReadyAsync`
  tolerates a brief `404` immediately after creation; `ResetPasswordAsync` accepts the
  API's optional reset token; `UpdateSubscriptionAsync` guards a null `events`;
  numeric values coerced to string preserve their exact token text.
- **Cleanup (DRY / KISS):** removed the dead `Assignment.Expiration` property
  (the API only uses `expires_at`) and the redundant `signer_ids` request field;
  `DocumentDetails`/`TemplateDetails` extend their list counterparts and document
  and template pages share a `PageBase`; exception leaf types are `sealed`.
- **Packaging:** deterministic / CI builds for reproducible symbol packages.

## 1.1.1

- **Packaging / CI:** added a GitHub Packages publish workflow and symbol
  (`snupkg`) packages. No library or API-surface changes.

## 1.1.0

- **New: Tags.** Added `client.Tags` (`TagResource`) covering the complete tag surface:
  - Workspace tags: `ListAsync` (with `search`), `CreateAsync`,
    `UpdateAsync`, `DeleteAsync` (with `force`).
  - Document tags: `AddToDocumentAsync` (append), `SetForDocumentAsync`
    (replace / clear), `ListForDocumentAsync`, `RemoveFromDocumentAsync`.
  - Added the `Tag`, `CreateTagRequest`, and `UpdateTagRequest` models.
- **Model fidelity** (additive, backward-compatible):
  - `DocumentListItem` and `DocumentDetails` now expose the `tags` array
    returned by the API.
  - `AssignmentCostEstimate` now includes the documented `blocking_reason`
    and `message` fields.
  - `AssignmentSigner` now includes `step` (signing order), `notified`, and
    `notification_history`.

## 1.0.1

- **Bug fix** (data loss): `CreateSignerRequest`, `UpdateSignerRequest`,
  `ConfirmSignerDataRequest`, and `UploadAndRequestSignaturesSigner` now
  serialize `WhatsAppPhoneNumber` as `whatsapp_phone_number` instead of
  the incorrect `whats_app_phone_number` produced by the default snake_case
  policy. Phone numbers passed to those endpoints were previously silently
  dropped by the API.
- **Bug fix**: `SignAssignmentValue` now serializes its keys as
  `itemId`, `fieldId`, `pageId`, `value` (camelCase). Per the Assinafy
  docs the Sign endpoint is the one place the API expects camelCase,
  unlike the rest of the surface which uses snake_case.
- Removed `DocumentResource.UpdateAsync` (and the orphaned
  `UpdateDocumentRequest` model) and `DocumentResource.GetAssignmentsAsync`.
  Both targeted endpoints (`PUT /documents/{id}` and
  `GET /documents/{id}/assignments`) are not part of the documented API
  and return `404` on the live service.

## 1.0.0

- Aligned the SDK surface with the documented Assinafy API at `https://api.assinafy.com.br/v1/docs`.
- Added documented resources for authentication, fields, public documents, signer-facing signing flows, and signature images.
- Fixed request URI handling so the `/v1` base path is preserved for all relative SDK requests.
- Removed undocumented workspace CRUD and webhook HMAC verifier helpers.
- Removed Docker-only repository scaffolding; tests run with the .NET SDK via `dotnet test Assinafy.Sdk.sln`.
- Updated models for documented document, signer, assignment, template, field, webhook, authentication, and public document response shapes.
- Added focused tests for the documented SDK resources and HTTP request serialization.
