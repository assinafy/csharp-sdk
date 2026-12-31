using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests;

public sealed class ReliabilityRegressionTests
{
    [Theory]
    [InlineData("invalid")]
    [InlineData("image/png\r\nX-Injected: yes")]
    public async Task ImageUploads_RejectMalformedContentTypeWithinSdkExceptions(string contentType)
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var image = new MemoryStream([1]);
        var accounts = new AccountResource(http, "account");
        var signatures = new SignatureResource(http);

        await ((Func<Task>)(() => accounts.UploadLogoAsync(image, "logo.png", contentType)))
            .Should().ThrowAsync<ValidationException>();
        await ((Func<Task>)(() => signatures.UploadAsync(image, "code", contentType: contentType)))
            .Should().ThrowAsync<ValidationException>();
        image.CanRead.Should().BeTrue();
        handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void SuppliedHttpClient_IgnoresInvalidOptionTimeout(int timeoutMilliseconds)
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var originalTimeout = TimeSpan.FromSeconds(17);
        http.Timeout = originalTimeout;

        using var client = new AssinafyClient(new AssinafyClientOptions
        {
            ApiKey = "key",
            AccountId = "account",
            Timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds),
        }, http);

        http.Timeout.Should().Be(originalTimeout);
        handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("key\r\nInjected: value", null)]
    [InlineData(null, "invalid token")]
    public void InvalidCredentials_AreRejectedBeforeRequest(string? apiKey, string? token)
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);

        var act = () =>
        {
            using var client = new AssinafyClient(new AssinafyClientOptions
            {
                ApiKey = apiKey,
                Token = token,
                AccountId = "account",
            }, http);
        };

        act.Should().Throw<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task OutboundSerializationFailure_IsWrappedBeforeRequest()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var resource = new FieldResource(http, "account");
        var cyclicValue = new List<object>();
        cyclicValue.Add(cyclicValue);

        var act = () => resource.ValidateAsWorkspaceAsync(
            "field",
            new ValidateFieldValueRequest { Value = cyclicValue });

        var exception = (await act.Should().ThrowAsync<SerializationException>()).Which;
        exception.InnerException.Should().BeOfType<JsonException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public void SecretBearingRecords_RedactStringFormatting()
    {
        const string secret = "sensitive-value";
        object[] values =
        [
            new OAuthPkcePair { CodeVerifier = secret, CodeChallenge = secret },
            new OAuthTokenResult { AccessToken = secret, RefreshToken = secret, IdToken = secret },
            new WebhookEndpoint { Secret = secret },
            new WebhookEndpointSecret { Secret = secret },
            new WebhookDispatch { Payload = JsonSerializer.SerializeToElement(new { signing_url = secret }) },
            new WebhookEvent { Object = JsonSerializer.SerializeToElement(new { signing_url = secret }) },
            new IdentityVerificationStatus { Url = secret },
            new IdentityVerificationSession { Url = secret },
            new CertificateStartResult { Token = secret },
            new SigningUrl { Url = secret },
            new EmbedSession { Url = secret },
            new EmbedSessionExchange { SignerAccessCode = secret },
            new WhatsAppNotificationButton { Url = secret },
            new WhatsAppNotification { Body = secret },
            new DocumentListItem { SigningUrl = secret },
            new DocumentDetails { SigningUrl = secret },
            new DocumentEnvelope { SigningUrls = [new SigningUrl { Url = secret }] },
        ];

        foreach (var value in values)
        {
            var formatted = value.ToString();
            formatted.Should().Contain("<redacted>");
            formatted.Should().NotContain(secret);
        }
    }

    [Fact]
    public async Task WaitUntilReady_RetriesNotFoundUntilDeadlineAndPreservesFailure()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var resource = new DocumentResource(http, "account");

        var warmup = () => resource.GetAsync("warmup");
        (await warmup.Should().ThrowAsync<ApiException>()).Which.StatusCode.Should().Be(404);
        handler.Requests.Clear();
        handler.RequestBodies.Clear();

        var act = () => resource.WaitUntilReadyAsync(
            "document",
            TimeSpan.FromSeconds(1),
            TimeSpan.FromMilliseconds(1));

        var exception = (await act.Should().ThrowAsync<ValidationException>()).Which;
        exception.InnerException.Should().BeOfType<ApiException>()
            .Which.StatusCode.Should().Be(404);
        handler.Requests.Count.Should().BeGreaterThan(3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2147483647")]
    public async Task FindByEmail_PagesWithoutLastPageHeader(string? total)
    {
        var handler = new FakeHttpMessageHandler();
        var firstPage = new[]
        {
            new { id = "other", full_name = "Other", email = "other@example.com" },
        };
        handler.AddJsonResponse(
            HttpMethod.Get,
            "&page=1",
            FakeHttpMessageHandler.ApiOk(firstPage),
            headers: total is null ? null : new Dictionary<string, string>
            {
                ["X-Pagination-Total-Count"] = total,
                ["X-Pagination-Per-Page"] = "50",
            });
        handler.AddJsonResponse(
            HttpMethod.Get,
            "&page=2",
            FakeHttpMessageHandler.ApiOk(new[]
            {
                new { id = "target", full_name = "Target", email = "target@example.com" },
            }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var resource = new SignerResource(http, "account");

        var result = await resource.FindByEmailAsync("target@example.com");

        result.Should().NotBeNull();
        result!.Id.Should().Be("target");
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task FindByEmail_StopsWhenServerRepeatsAPageWithoutMetadata()
    {
        var handler = new FakeHttpMessageHandler();
        var repeatedPage = new[]
        {
            new { id = "other", full_name = "Other", email = "other@example.com" },
        };
        handler.AddJsonResponse(HttpMethod.Get, "&page=1", FakeHttpMessageHandler.ApiOk(repeatedPage));
        handler.AddJsonResponse(HttpMethod.Get, "&page=2", FakeHttpMessageHandler.ApiOk(repeatedPage));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var resource = new SignerResource(http, "account");

        var result = await resource.FindByEmailAsync("target@example.com");

        result.Should().BeNull();
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task PdfUploads_RejectUnreadableStreamsBeforeRequest()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var documents = new DocumentResource(http, "account");
        var templates = new TemplateResource(http, "account");
        var documentStream = new MemoryStream([1]);
        var templateStream = new MemoryStream([1]);
        documentStream.Dispose();
        templateStream.Dispose();

        await ((Func<Task>)(() => documents.UploadAsync(documentStream, "document.pdf")))
            .Should().ThrowAsync<ValidationException>();
        await ((Func<Task>)(() => templates.CreateAsync(templateStream, "template.pdf")))
            .Should().ThrowAsync<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task PdfUploads_RejectPositionPastLengthBeforeRequest()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var documents = new DocumentResource(http, "account");
        var templates = new TemplateResource(http, "account");
        using var documentStream = new MemoryStream([1]);
        using var templateStream = new MemoryStream([1]);
        documentStream.Position = documentStream.Length + 1;
        templateStream.Position = templateStream.Length + 1;

        await ((Func<Task>)(() => documents.UploadAsync(documentStream, "document.pdf")))
            .Should().ThrowAsync<ValidationException>();
        await ((Func<Task>)(() => templates.CreateAsync(templateStream, "template.pdf")))
            .Should().ThrowAsync<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }
}
