using System.Text.Json;
using System.Text.Json.Serialization;
using Assinafy.Sdk.Support;

namespace Assinafy.Sdk.Models;

/// <summary>The account's oldest webhook endpoint, as exposed by the <c>/webhooks/subscriptions</c> routes.</summary>
public sealed record WebhookSubscription
{
    /// <summary>Event type codes subscribed for delivery (see <see cref="WebhookEventTypeInfo"/>).</summary>
    [JsonPropertyName("events")]
    public IReadOnlyList<string> Events { get; init; } = [];

    /// <summary>Whether webhook delivery is currently active.</summary>
    [JsonPropertyName("is_active")]
    public bool IsActive { get; init; }

    /// <summary>Whether deliveries are paused after ten consecutive failures while the API probes for recovery.</summary>
    [JsonPropertyName("is_held")]
    public bool IsHeld { get; init; }

    /// <summary>Unix timestamp in seconds when the delivery pause began, or <see langword="null"/> while deliveries run.</summary>
    [JsonPropertyName("held_since")]
    public long? HeldSince { get; init; }

    /// <summary>Webhook endpoint URL that receives events, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    /// <summary>Contact email that receives important webhook-communication notices, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>ISO-8601 date-time when the subscription was last updated, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>A webhook event type that can be subscribed to, as returned by <c>GET /webhooks/event-types</c>.</summary>
public sealed record WebhookEventTypeInfo
{
    /// <summary>Event type code (e.g. <c>document_ready</c>).</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable description of when the event is triggered.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;
}

/// <summary>A single webhook delivery-history entry.</summary>
public sealed record WebhookDispatch
{
    /// <summary>Resource type discriminator; <c>activity_dispatching_history</c> in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>The dispatch entry's unique identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Event type that triggered the dispatch, or <see langword="null"/> when its activity no longer exists.</summary>
    [JsonPropertyName("event")]
    public string? Event { get; init; }

    /// <summary>Internal activity ID associated with the dispatch.</summary>
    [JsonPropertyName("activity_id")]
    public long ActivityId { get; init; }

    /// <summary>URL that received the request, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("endpoint")]
    public string? Endpoint { get; init; }

    /// <summary>ID of the webhook endpoint the delivery was sent to, or <see langword="null"/> once that endpoint is deleted.</summary>
    [JsonPropertyName("endpoint_id")]
    public string? EndpointId { get; init; }

    /// <summary>JSON payload sent to the endpoint, which deserializes into <see cref="WebhookEvent"/>. Its dates are ISO-8601 text here, unlike the delivered body. <see langword="null"/> unless the caller is an owner of the workspace.</summary>
    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; init; }

    /// <summary>Whether delivery succeeded.</summary>
    [JsonPropertyName("delivered")]
    public bool Delivered { get; init; }

    /// <summary>The request's webhook-id header, unchanged across attempts for the same event and endpoint; absent on older history entries.</summary>
    [JsonPropertyName("webhook_id")]
    public string? WebhookId { get; init; }

    /// <summary>Attempt number for this event and endpoint, starting at one; absent on older history entries.</summary>
    [JsonPropertyName("attempt")]
    public int? Attempt { get; init; }

    /// <summary>Delivery kind: scheduled, probe for a paused endpoint, or manual retry/test; absent on older history entries.</summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; init; }

    /// <summary>Whether another attempt follows this one; false for successful deliveries and the last failed attempt. It can stay true on the last entry when an attempt could not be prepared by the API.</summary>
    [JsonPropertyName("will_retry")]
    public bool WillRetry { get; init; }

    /// <summary>Milliseconds until the endpoint answered or failed; null when no request was sent or duration was not measured.</summary>
    [JsonPropertyName("duration_ms")]
    public long? DurationMs { get; init; }

    /// <summary>HTTP status code returned by the endpoint, or <see langword="null"/> when the connection failed.</summary>
    [JsonPropertyName("http_status")]
    public int? HttpStatus { get; init; }

    /// <summary>Start of the endpoint response body as UTF-8 text of up to 2000 bytes; a longer one ends in <c>... (truncated)</c>. <see langword="null"/> when unset or when the caller is not an owner of the workspace.</summary>
    [JsonPropertyName("response_body")]
    public string? ResponseBody { get; init; }

    /// <summary>Delivery error message, if any. For an owner of the workspace it can quote the endpoint's response.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; init; }

    /// <summary>ISO-8601 date-time when the dispatch was created.</summary>
    [JsonPropertyName("created_at")]
    public string CreatedAt { get; init; } = string.Empty;

    /// <summary>ISO-8601 date-time when the dispatch was last updated, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }

    /// <summary>Returns a redacted representation that does not expose the delivered payload.</summary>
    public override string ToString() => $"{nameof(WebhookDispatch)} {{ <redacted> }}";
}

/// <summary>Body for <c>PUT /accounts/{account_id}/webhooks/subscriptions</c> — update the account's oldest webhook endpoint, creating it when the account has none.</summary>
public sealed class UpdateWebhookSubscriptionRequest
{
    /// <summary>Event type codes to subscribe to (see <c>GET /webhooks/event-types</c>).</summary>
    public required IReadOnlyList<string> Events { get; set; }

    /// <summary>Whether events should be delivered to the webhook.</summary>
    public required bool IsActive { get; set; }

    /// <summary>The URL that will receive events.</summary>
    public required string Url { get; set; }

    /// <summary>Email that receives important webhook-communication notices.</summary>
    public required string Email { get; set; }
}

/// <summary>Query parameters for listing webhook delivery history (<c>GET /accounts/{account_id}/webhooks</c>).</summary>
public sealed class ListDispatchesParams
{
    /// <summary>Sort by <c>created_at</c> or <c>delivered</c>; prefix with <c>-</c> for descending. Defaults to <c>-created_at</c>.</summary>
    public string? Sort { get; set; }

    /// <summary>Page number to retrieve.</summary>
    public int? Page { get; set; }

    /// <summary>Items per page (default 20).</summary>
    public int? PerPage { get; set; }

    /// <summary>Only deliveries to this webhook endpoint (query <c>endpoint_id</c>).</summary>
    public string? EndpointId { get; set; }

    /// <summary>Filter by event type (e.g. <c>document_ready</c>).</summary>
    public string? Event { get; set; }

    /// <summary>Filter by delivery status — <see langword="true"/> for delivered, <see langword="false"/> for failed.</summary>
    public bool? Delivered { get; set; }

    /// <summary>Unix timestamp in seconds; include only entries at or after this time.</summary>
    public long? From { get; set; }

    /// <summary>Unix timestamp in seconds; include only entries at or before this time.</summary>
    public long? To { get; set; }
}

/// <summary>A URL that receives the account's webhook events. Every active endpoint subscribed to an event receives it.</summary>
public sealed record WebhookEndpoint
{
    /// <summary>Resource type discriminator, present in single-resource responses.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Endpoint ID.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Label to tell endpoints apart, or <see langword="null"/> when unset.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>HTTPS URL that receives the events, or <see langword="null"/> on an endpoint switched off before it was set up.</summary>
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    /// <summary>Contact email for delivery-failure notices.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>Event type codes delivered to this endpoint (see <see cref="WebhookEventTypeInfo"/>).</summary>
    [JsonPropertyName("events")]
    public IReadOnlyList<string> Events { get; init; } = [];

    /// <summary>Whether events are delivered to this endpoint.</summary>
    [JsonPropertyName("is_active")]
    public bool IsActive { get; init; }

    /// <summary>Whether deliveries are paused after ten consecutive failures. Sending the URL for an active endpoint, or sending is_active: true, lifts the pause and queues missed events oldest first.</summary>
    [JsonPropertyName("is_held")]
    public bool IsHeld { get; init; }

    /// <summary>Unix timestamp in seconds when the delivery pause began, or <see langword="null"/> while deliveries run.</summary>
    [JsonPropertyName("held_since")]
    public long? HeldSince { get; init; }

    /// <summary>Whether deliveries carry a <c>webhook-signature</c> header (see <see cref="Webhooks.WebhookSignature"/>).</summary>
    [JsonPropertyName("signing_enabled")]
    public bool SigningEnabled { get; init; }

    /// <summary>Signing secret returned once when creating a signed endpoint or enabling signing; absent from list and view responses. Store it securely. OAuth integrations cannot read it later but can rotate it with webhooks:write.</summary>
    [JsonPropertyName("secret")]
    public string? Secret { get; init; }

    /// <summary>ISO-8601 date-time when the endpoint was created.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>ISO-8601 date-time when the endpoint was last updated.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }

    /// <summary>Returns a redacted representation that does not expose the signing secret.</summary>
    public override string ToString() => $"{nameof(WebhookEndpoint)} {{ <redacted> }}";
}

/// <summary>An endpoint's Standard Webhooks signing secret.</summary>
public sealed record WebhookEndpointSecret
{
    /// <summary><c>whsec_</c> followed by the base64-encoded key. Pass it to <see cref="Webhooks.WebhookSignature.Verify"/>.</summary>
    [JsonPropertyName("secret")]
    public string Secret { get; init; } = string.Empty;

    /// <summary>ISO-8601 expiry of the replaced secret when rotation used keep_previous: true; otherwise absent.</summary>
    [JsonPropertyName("previous_secret_expires_at")]
    public string? PreviousSecretExpiresAt { get; init; }

    /// <summary>Returns a redacted representation that does not expose the signing secret.</summary>
    public override string ToString() => $"{nameof(WebhookEndpointSecret)} {{ <redacted> }}";
}

/// <summary>Body for <c>POST /accounts/{account_id}/webhooks/endpoints</c>.</summary>
public sealed class CreateWebhookEndpointRequest
{
    /// <summary>HTTPS URL that receives the events. Must differ from every other endpoint of the workspace.</summary>
    public required string Url { get; set; }

    /// <summary>Contact email for delivery-failure notices.</summary>
    public required string Email { get; set; }

    /// <summary>Event type codes to deliver (see <c>GET /webhooks/event-types</c>).</summary>
    public required IReadOnlyList<string> Events { get; set; }

    /// <summary>Label to tell endpoints apart, or <see langword="null"/> to omit.</summary>
    public string? Name { get; set; }

    /// <summary>Whether events are delivered; the API defaults to <see langword="true"/> when omitted.</summary>
    public bool? IsActive { get; set; }

    /// <summary>Sign deliveries with a Standard Webhooks signature; the API defaults to <see langword="false"/> when omitted.</summary>
    public bool? SigningEnabled { get; set; }
}

/// <summary>Body for <c>PUT /accounts/{account_id}/webhooks/endpoints/{endpoint_id}</c>. Only non-null properties are sent and updated.</summary>
public sealed class UpdateWebhookEndpointRequest
{
    /// <summary>New URL; must not be used by another endpoint of the workspace.</summary>
    public string? Url { get; set; }

    /// <summary>New contact email for delivery-failure notices.</summary>
    public string? Email { get; set; }

    /// <summary>New list of event type codes to deliver.</summary>
    public IReadOnlyList<string>? Events { get; set; }

    /// <summary>New label.</summary>
    public string? Name { get; set; }

    /// <summary>Whether events are delivered.</summary>
    public bool? IsActive { get; set; }

    /// <summary><see langword="true"/> generates a secret when the endpoint has none and keeps the current one otherwise; <see langword="false"/> discards the secret.</summary>
    public bool? SigningEnabled { get; set; }
}

/// <summary>
/// The JSON body Assinafy POSTs to a webhook endpoint. Deserialize the raw body with
/// <see cref="JsonSerializer"/> after checking it with <see cref="Webhooks.WebhookSignature.Verify"/>.
/// </summary>
public sealed record WebhookEvent
{
    /// <summary>Internal activity ID that produced the event. Deduplicate with the <c>webhook-id</c> header instead, which also tells deliveries of one event to different endpoints apart.</summary>
    [JsonPropertyName("id")]
    public long Id { get; init; }

    /// <summary>Event type code (e.g. <c>document_ready</c>).</summary>
    [JsonPropertyName("event")]
    public string Event { get; init; } = string.Empty;

    /// <summary>Reserved by the delivery contract; currently always null.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>Event-specific parameters (keys vary per event), or <see langword="null"/>.</summary>
    [JsonPropertyName("payload")]
    public JsonElement? Payload { get; init; }

    /// <summary>Where the action was triggered from, or <see langword="null"/>: <c>ip</c> and <c>user-agent</c>, each possibly <see langword="null"/>, and for some events a <c>location</c> with whichever of <c>city</c>, <c>region</c>, <c>region_code</c>, <c>postal_code</c>, <c>country</c>, <c>continent</c>, <c>latitude</c>, <c>longitude</c>, <c>timezone</c> and <c>metro_code</c> are known. This is personal data: store only what you need.</summary>
    [JsonPropertyName("origin")]
    public JsonElement? Origin { get; init; }

    /// <summary>Unix timestamp (seconds) when the event was recorded. The ISO-8601 text in delivery history is converted.</summary>
    [JsonPropertyName("created_at")]
    [JsonConverter(typeof(UnixSecondsJsonConverter))]
    public long CreatedAt { get; init; }

    /// <summary>The entity that performed the action; its <c>type</c> property names it: <c>User</c>, <c>Signer</c> or <c>Account</c>, the document itself for expiration and reminder events, or the endpoint itself in a <c>webhook_test</c>.</summary>
    [JsonPropertyName("subject")]
    public JsonElement Subject { get; init; }

    /// <summary>The entity the action was performed on, with its relationships expanded; discriminated by its <c>type</c> property.</summary>
    [JsonPropertyName("object")]
    public JsonElement Object { get; init; }

    /// <summary>ID of the account that owns the event.</summary>
    [JsonPropertyName("account_id")]
    public string AccountId { get; init; } = string.Empty;

    /// <summary>Returns a redacted representation that does not expose event payloads or signing links.</summary>
    public override string ToString() => $"{nameof(WebhookEvent)} {{ <redacted> }}";
}
