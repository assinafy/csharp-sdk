using System.Text;
using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class DocumentResourceTests
{
    private static DocumentResource CreateResource(FakeHttpMessageHandler handler, string? accountId = "acc")
        => new(FakeHttpMessageHandler.CreateClient(handler), accountId);

    [Fact]
    public async Task Upload_ThrowsForUnsupportedFile()
    {
        var handler = new FakeHttpMessageHandler();
        var resource = CreateResource(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        var act = () => resource.UploadAsync(stream, "document.txt");

        await act.Should().ThrowAsync<ValidationException>().WithMessage("*PDF*");
    }

    [Theory]
    [InlineData("document.PDF", "application/pdf")]
    [InlineData("document.doc", "application/msword")]
    [InlineData("document.DOCX", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("document.odt", "application/vnd.oasis.opendocument.text")]
    public async Task Upload_SendsSupportedFileWithItsMimeType(string fileName, string contentType)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/v1/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status = "uploaded" }));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("file-content"));

        var result = await CreateResource(handler).UploadAsync(stream, fileName);

        result.Id.Should().Be("doc-1");
        handler.Requests.Single().RequestUri!.AbsolutePath.Should().Be("/v1/accounts/acc/documents");
        handler.RequestBodies.Single().Should().Contain($"Content-Type: {contentType}")
            .And.Contain(fileName).And.Contain("file-content");
        stream.CanRead.Should().BeTrue();
    }

    [Fact]
    public async Task Upload_RejectsStreamOverTheSharedUploadCap()
    {
        var handler = new FakeHttpMessageHandler();
        var resource = CreateResource(handler);
        using var stream = new MemoryStream(new byte[25 * 1024 * 1024 + 1]);

        var act = () => resource.UploadAsync(stream, "contract.pdf");

        await act.Should().ThrowAsync<ValidationException>().WithMessage("Document file size*25MB*");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_PostsToAccountsDocumentsWithoutDroppingV1()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/v1/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "doc-1",
                name = "contract.pdf",
                status = "uploaded",
                account_id = "acc",
                created_at = "2026-01-01",
                updated_at = "2026-01-01",
                is_closed = false,
                pages = Array.Empty<object>(),
            }));

        var resource = CreateResource(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("pdf-data"));
        var result = await resource.UploadAsync(stream, "contract.pdf");

        result.Id.Should().Be("doc-1");
        stream.CanRead.Should().BeTrue("the SDK must not dispose caller-owned streams");
        handler.Requests.Should().Contain(r =>
            r.RequestUri!.PathAndQuery.Contains("/v1/accounts/acc/documents") &&
            r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Upload_ValidatesOnlyBytesRemainingInSeekableStream()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "doc-1",
                name = "contract.pdf",
                status = "uploaded",
                created_at = "2026-01-01",
                is_closed = false,
                pages = Array.Empty<object>(),
            }));

        var resource = CreateResource(handler);
        using var stream = new MemoryStream(new byte[25 * 1024 * 1024 + 1]);
        stream.Position = stream.Length - 1;

        var result = await resource.UploadAsync(stream, "contract.pdf");

        result.Id.Should().Be("doc-1");
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task Upload_ThrowsSerializationExceptionWhenResponseHasNoDocumentId()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "",
                name = "contract.pdf",
                status = "uploaded",
                created_at = "2026-01-01",
                is_closed = false,
                pages = Array.Empty<object>(),
            }));

        var resource = CreateResource(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("pdf"));

        await ((Func<Task>)(() => resource.UploadAsync(stream, "contract.pdf")))
            .Should().ThrowAsync<SerializationException>()
            .WithMessage("*no document ID*");
    }

    [Fact]
    public async Task WaitUntilReady_RejectsNonPositiveTimingValues()
    {
        var resource = CreateResource(new FakeHttpMessageHandler());

        await ((Func<Task>)(() => resource.WaitUntilReadyAsync("doc-1", TimeSpan.Zero)))
            .Should().ThrowAsync<ValidationException>();
        await ((Func<Task>)(() => resource.WaitUntilReadyAsync(
                "doc-1", TimeSpan.FromSeconds(1), TimeSpan.Zero)))
            .Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task WaitUntilReady_PreservesLastTransportFailureOnTimeout()
    {
        using var http = new HttpClient(new AlwaysFailingHandler())
        {
            BaseAddress = new Uri("https://api.assinafy.com.br/v1/"),
        };
        var resource = new DocumentResource(http, "acc");

        var exception = (await ((Func<Task>)(() => resource.WaitUntilReadyAsync(
                "doc-1",
                TimeSpan.FromMilliseconds(25),
                TimeSpan.FromMilliseconds(1))))
            .Should().ThrowAsync<ValidationException>()).Which;

        exception.InnerException.Should().BeOfType<NetworkException>();
    }

    [Fact]
    public async Task WaitUntilReady_TreatsRateLimitsAsTransient()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(
            HttpMethod.Get,
            "/documents/doc-1",
            new { status = 429, message = "Rate limited", data = (object?)null },
            System.Net.HttpStatusCode.TooManyRequests);
        var resource = CreateResource(handler);

        var exception = (await ((Func<Task>)(() => resource.WaitUntilReadyAsync(
                "doc-1",
                TimeSpan.FromMilliseconds(25),
                TimeSpan.FromMilliseconds(1))))
            .Should().ThrowAsync<ValidationException>()).Which;

        exception.InnerException.Should().BeOfType<ApiException>()
            .Which.StatusCode.Should().Be(429);
    }

    [Fact]
    public async Task ListStatuses_CallsDocumentStatuses()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/statuses",
            FakeHttpMessageHandler.ApiOk(new[] { new { code = "uploaded", deletable = false } }));

        var resource = CreateResource(handler);
        var result = await resource.ListStatusesAsync();

        result.Should().ContainSingle(s => s.Code == "uploaded");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/documents/statuses");
    }

    [Theory]
    [InlineData("certificating")]
    [InlineData("pending_identity_review")]
    public async Task WaitUntilReady_ReturnsOnceSigningHasMovedPastProcessing(string status)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status }));

        var result = await CreateResource(handler).WaitUntilReadyAsync(
            "doc-1", TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1));

        result.Status.Should().Be(status);
        handler.Requests.Should().ContainSingle()
            .Which.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1");
    }

    [Theory]
    [InlineData("rejected_by_signer")]
    [InlineData("rejected_by_user")]
    [InlineData("expired")]
    [InlineData("failed")]
    public async Task WaitUntilReady_ThrowsNamingTheTerminalStatus(string status)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status }));

        var act = () => CreateResource(handler).WaitUntilReadyAsync(
            "doc-1", TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1));

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Message.Should().Be($"Document reached terminal status: {status}");
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task List_ReturnsPaginationMetaFromHeaders()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(
            HttpMethod.Get,
            "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()),
            headers: new Dictionary<string, string>
            {
                ["x-pagination-current-page"] = "2",
                ["x-pagination-per-page"] = "20",
                ["x-pagination-total-count"] = "45",
                ["x-pagination-page-count"] = "3",
            });

        var resource = CreateResource(handler);
        var result = await resource.ListAsync(new Dictionary<string, string?> { ["page"] = "2" });

        result.Meta!.CurrentPage.Should().Be(2);
        result.Meta.PerPage.Should().Be(20);
        result.Meta.Total.Should().Be(45);
        result.Meta.LastPage.Should().Be(3);
    }

    [Fact]
    public async Task Get_CallsDocumentsEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "doc-1",
                name = "contract.pdf",
                status = "pending_signature",
                created_at = 1767225600,
                updated_at = 1767225601,
                is_closed = false,
                pages = Array.Empty<object>(),
            }));

        var resource = CreateResource(handler);
        var result = await resource.GetAsync("doc-1");

        result.Id.Should().Be("doc-1");
        result.CreatedAt.Should().Be("1767225600");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1");
    }

    [Fact]
    public async Task CreateFromTemplate_PostsToCorrectEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/templates/tmpl-1/documents",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "doc-1",
                name = "From Template",
                status = "uploaded",
                created_at = "2026-01-01",
                updated_at = "2026-01-01",
                is_closed = false,
                pages = Array.Empty<object>(),
            }));

        var resource = CreateResource(handler);
        var result = await resource.CreateFromTemplateAsync(
            "tmpl-1",
            [new TemplateSigner { RoleId = "role-1", Id = "signer-1" }]);

        result.Id.Should().Be("doc-1");
        handler.Requests.Should().Contain(r =>
            r.RequestUri!.PathAndQuery.Contains("/accounts/acc/templates/tmpl-1/documents"));
    }

    [Fact]
    public async Task CreateFromTemplate_RejectsMissingEditorValueBeforeTransport()
    {
        var handler = new FakeHttpMessageHandler();
        var resource = CreateResource(handler);

        var act = () => resource.CreateFromTemplateAsync(
            "tmpl-1",
            [new TemplateSigner { RoleId = "role-1", Id = "signer-1" }],
            new CreateDocumentFromTemplateOptions
            {
                EditorFields = [new TemplateEditorField { FieldId = "field-1", Value = null! }],
            });

        await act.Should().ThrowAsync<ValidationException>()
            .WithMessage("*editor field value*");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task EstimateFromTemplate_SendsOnlyEstimateSignerFields()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/templates/tmpl-1/documents/estimate-cost",
            FakeHttpMessageHandler.ApiOk(new
            {
                documents = 1,
                total_credits = 0.45m,
                has_sufficient_resources = true,
            }));

        var resource = CreateResource(handler);
        await resource.EstimateCostFromTemplateAsync(
            "tmpl-1",
            [new TemplateSigner { RoleId = "role-1", VerificationMethod = SignerChannels.Whatsapp }]);

        var signer = JsonDocument.Parse(handler.RequestBodies.Last()).RootElement
            .GetProperty("signers")[0];
        signer.GetProperty("role_id").GetString().Should().Be("role-1");
        signer.GetProperty("verification_method").GetString().Should().Be("Whatsapp");
        signer.TryGetProperty("id", out _).Should().BeFalse();
        signer.TryGetProperty("step", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplatePayload_PreservesExplicitEmptyNotificationMethods(bool estimate)
    {
        var payload = DocumentResource.BuildTemplateSigners(
            [new TemplateSigner { RoleId = "role", Id = "signer", NotificationMethods = [] }], estimate);

        var signer = JsonSerializer.SerializeToElement(payload)[0];
        signer.GetProperty("notification_methods").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Verify_CallsVerifyEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/abc123/verify",
            FakeHttpMessageHandler.ApiOk(new { hash = "abc123", is_valid = true }));

        var resource = new DocumentResource(
            FakeHttpMessageHandler.CreateClient(handler),
            "acc",
            request => request.Headers.Add("X-Api-Key", "must-not-leak"));
        var result = await resource.VerifyAsync("abc123");

        result.IsValid.Should().BeTrue();
        result.AgreementCode.Should().BeNull();
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/documents/abc123/verify");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
    }

    [Fact]
    public async Task Verify_ReadsTheCertificateAgreementCode()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/abc123/verify",
            FakeHttpMessageHandler.ApiOk(new
            {
                hash = "abc123",
                agreement_code = "550E8400-E29B-41D4-A716-446655440000",
                is_valid = true,
            }));

        var result = await CreateResource(handler).VerifyAsync("abc123");

        result.AgreementCode.Should().Be("550E8400-E29B-41D4-A716-446655440000");
    }

    [Fact]
    public async Task Delete_CallsDeleteEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Delete, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        var resource = CreateResource(handler);
        await resource.DeleteAsync("doc-1");

        var request = handler.Requests.Should().ContainSingle().Subject;
        request.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1");
        request.Method.Should().Be(HttpMethod.Delete);
    }

    [Fact]
    public async Task Delete_UnassignedOnlyPreservesTheQueryOption()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Delete, "/documents/doc-1?unassigned_only=true",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        await CreateResource(handler).DeleteIfUnassignedAsync("doc-1");

        var request = handler.Requests.Should().ContainSingle().Subject;
        request.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1?unassigned_only=true");
        request.Method.Should().Be(HttpMethod.Delete);
    }

    [Fact]
    public async Task Cancel_PutsCancelEndpointWithoutBodyAndReturnsDocument()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/documents/doc%2F1/cancel",
            FakeHttpMessageHandler.ApiOk(new { id = "doc/1", name = "contract.pdf", status = "rejected_by_user" }));

        var document = await CreateResource(handler).CancelAsync("doc/1");

        document.Status.Should().Be("rejected_by_user");
        var request = handler.Requests.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Put);
        request.RequestUri!.AbsolutePath.Should().EndWith("/v1/documents/doc%2F1/cancel");
        request.Content.Should().BeNull();
    }

    private sealed class AlwaysFailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("simulated transport failure");
    }
}
