using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class RequestValidationTests
{
    private readonly FakeHttpMessageHandler _handler = new();

    private AssinafyClient Client() => new(new AssinafyClientOptions { AccountId = "acc", ApiKey = "example-key" },
        FakeHttpMessageHandler.CreateClient(_handler));

    [Fact]
    public async Task AccountUpdate_SendsOnlySetPropertiesAndExplicitNullForClearedColors()
    {
        using var client = Client();
        _handler.AddJsonResponse(HttpMethod.Put, "/v1/accounts/acc", FakeHttpMessageHandler.ApiOk(new { id = "acc", name = "Acme" }));

        await client.Accounts.UpdateAsync(new() { ClearPrimaryColor = true, SecondaryColor = "ffffff" });
        await client.Accounts.UpdateAsync(new() { Name = "Acme", NotificationSenderType = "User", PrimaryColor = "0055ff", ClearSecondaryColor = true, RequireMfa = false });
        await client.Accounts.UpdateAsync(new());

        _handler.RequestBodies.Should().Equal(
            """{"primary_color":null,"secondary_color":"ffffff"}""",
            """{"name":"Acme","primary_color":"0055ff","secondary_color":null,"notification_sender_type":"User","require_mfa":false}""",
            "{}");
    }

    [Fact]
    public async Task AccountUpdate_RejectsSettingAndClearingTheSameColor()
    {
        using var client = Client();

        await FluentActions.Awaiting(() => client.Accounts.UpdateAsync(new() { PrimaryColor = "0055ff", ClearPrimaryColor = true }))
            .Should().ThrowAsync<ValidationException>();
        await FluentActions.Awaiting(() => client.Accounts.UpdateAsync(new() { SecondaryColor = "0055ff", ClearSecondaryColor = true }))
            .Should().ThrowAsync<ValidationException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EmbedExchange_SendsAnyReportedParentOriginUpToTheLimit()
    {
        using var client = Client();
        _handler.AddJsonResponse(HttpMethod.Post, "/v1/embed/sessions/token/exchange", FakeHttpMessageHandler.ApiOk(new { signer_access_code = "code" }));

        await client.Embed.ExchangeSessionAsync("token", "http://intranet.example.com/");
        _handler.RequestBodies.Single().Should().Be("""{"parent_origin":"http://intranet.example.com/"}""");

        await FluentActions.Awaiting(() => client.Embed.ExchangeSessionAsync("token", new string('a', 256)))
            .Should().ThrowAsync<ValidationException>();
        _handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task UploadHelper_RejectsUnknownMethodBeforeAnyRequest()
    {
        using var client = Client();
        using var file = new MemoryStream([1]);

        await FluentActions.Awaiting(() => client.UploadAndRequestSignaturesAsync(new()
        {
            FileStream = file,
            FileName = "contract.pdf",
            Method = "Collect",
            Entries = [new() { PageId = "page", Fields = [new() { SignerId = "s", FieldId = "f" }] }],
            Signers = [new() { FullName = "Alex Silva", Email = "alex@example.com" }],
        })).Should().ThrowAsync<ValidationException>().WithMessage("*method*");
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(SignerChannels.DigitalCertificate, null, "+5511999990001")]
    [InlineData(SignerChannels.Whatsapp, null, null)]
    [InlineData(null, SignerChannels.Whatsapp, null)]
    public async Task UploadHelper_RequiresTheNotifiedContactBeforeAnyRequest(string? verification, string? notification, string? phone)
    {
        using var client = Client();
        using var file = new MemoryStream([1]);

        await FluentActions.Awaiting(() => client.UploadAndRequestSignaturesAsync(new()
        {
            FileStream = file,
            FileName = "contract.pdf",
            Signers =
            [
                new()
                {
                    FullName = "Alex Silva",
                    WhatsAppPhoneNumber = phone,
                    VerificationMethod = verification,
                    NotificationMethods = notification is null ? null : [notification],
                },
            ],
        })).Should().ThrowAsync<ValidationException>();
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadHelper_RejectsFieldsOwnedByUnlistedSignersBeforeUpload(bool factory)
    {
        using var client = Client();
        using var file = new MemoryStream([1]);
        _handler.AddJsonResponse(HttpMethod.Post, "/v1/accounts/acc/signers", FakeHttpMessageHandler.ApiOk(new { id = "listed", full_name = "Alex Silva" }));
        AssignmentEntryField Field(string signer) => new()
        {
            SignerId = signer,
            FieldId = "field",
            DisplaySettings = new() { Left = 1, Top = 1, Width = 60, Height = 20, FontSize = 12 },
        };
        AssignmentEntry[] entries = [new() { PageId = "page", Fields = [Field("listed"), Field("stranger")] }];

        await FluentActions.Awaiting(() => client.UploadAndRequestSignaturesAsync(new()
        {
            FileStream = file,
            FileName = "contract.pdf",
            Method = AssignmentMethods.Collect,
            Entries = factory ? null : entries,
            EntriesFactory = factory ? _ => entries : null,
            Signers = [new() { FullName = "Alex Silva", WhatsAppPhoneNumber = "+5511999990001", VerificationMethod = SignerChannels.Whatsapp }],
        })).Should().ThrowAsync<ValidationException>().WithMessage("*listed*");
        _handler.Requests.Should().ContainSingle().Which.RequestUri!.AbsolutePath.Should().Be("/v1/accounts/acc/signers");
    }

    [Fact]
    public async Task WaitUntilReady_HonorsRetryAfter()
    {
        using var client = Client();
        _handler.AddJsonResponse(HttpMethod.Get, "/v1/documents/doc", new { status = 429, message = "Slow down" },
            System.Net.HttpStatusCode.TooManyRequests, new Dictionary<string, string> { ["Retry-After"] = "60" });

        var exception = (await FluentActions.Awaiting(() => client.Documents.WaitUntilReadyAsync(
                "doc", TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(1)))
            .Should().ThrowAsync<ValidationException>()).Which;

        exception.InnerException.Should().BeOfType<ApiException>().Which.StatusCode.Should().Be(429);
        _handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task WaitUntilReady_DropsAnErrorFollowedBySuccessfulReads()
    {
        var calls = 0;
        using var http = new HttpClient(new SequenceHandler(() => ++calls == 1
            ? new(System.Net.HttpStatusCode.ServiceUnavailable)
            : new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"status":200,"data":{"id":"doc","status":"uploaded"}}"""),
            }));
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "example-key" }, http);

        var exception = (await FluentActions.Awaiting(() => client.Documents.WaitUntilReadyAsync(
                "doc", TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(400)))
            .Should().ThrowAsync<ValidationException>()).Which;

        calls.Should().BeGreaterThan(1);
        exception.InnerException.Should().BeNull();
    }

    private sealed class SequenceHandler(Func<HttpResponseMessage> next) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(next());
    }

    [Fact]
    public async Task CollectWithApprovers_RequiresListedSigners()
    {
        using var client = Client();
        var request = new CreateAssignmentRequest
        {
            Method = AssignmentMethods.Collect,
            Approvers = [new() { Id = "approver" }],
            Entries =
            [
                new()
                {
                    PageId = "page",
                    Fields = [new() { SignerId = "s", FieldId = "f", DisplaySettings = new() { Left = 1, Top = 1, Width = 1, Height = 1, FontSize = 12 } }],
                },
            ],
        };

        await FluentActions.Awaiting(() => client.Assignments.CreateAsync("doc", request))
            .Should().ThrowAsync<ValidationException>().WithMessage("*approvers*");
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1767225600")]
    [InlineData("\"2026-01-01T00:00:00Z\"")]
    public void WebhookEvent_ReadsDeliveredAndHistoryDates(string createdAt)
    {
        var evt = System.Text.Json.JsonSerializer.Deserialize<WebhookEvent>(
            "{\"id\":1,\"event\":\"document_ready\",\"created_at\":" + createdAt +
            ",\"origin\":{\"ip\":null,\"user-agent\":null,\"location\":{\"country\":\"BR\"}}}")!;

        evt.CreatedAt.Should().Be(1767225600);
        evt.Origin!.Value.GetProperty("location").GetProperty("country").GetString().Should().Be("BR");
    }

    [Fact]
    public void AuthorizationUrl_KeepsTheEndpointQuery()
    {
        var url = OAuthResource.BuildAuthorizationUrl(new()
        {
            AuthorizationEndpoint = "https://auth.example.com/authorize?tenant=x",
            ClientId = "client",
            RedirectUri = "https://app.example.com/callback",
            Scopes = ["openid"],
            State = "state",
            CodeChallenge = "challenge",
        });

        url.AbsoluteUri.Should().StartWith("https://auth.example.com/authorize?tenant=x&response_type=code&");
    }
}
