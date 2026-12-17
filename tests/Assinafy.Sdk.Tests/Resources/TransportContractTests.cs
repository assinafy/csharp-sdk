using System.Net;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class TransportContractTests
{
    [Theory]
    [InlineData("X-Api-Key", "workspace-key")]
    [InlineData("Authorization", "Bearer workspace-token")]
    [InlineData("Cookie", "session=workspace-session")]
    [InlineData("Idempotency-Key", "shared")]
    public async Task SignerRequests_RejectInheritedRequestHeadersBeforeSending(string name, string value)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/sign", FakeHttpMessageHandler.ApiOk(new { id = "doc" }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "key" }, http);
        http.DefaultRequestHeaders.TryAddWithoutValidation(name, value);

        await ((Func<Task>)(() => client.Signing.GetAsync("signer-code")))
            .Should().ThrowAsync<ValidationException>();

        handler.Requests.Should().BeEmpty();
        http.DefaultRequestHeaders.Contains(name).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    public async Task Get_RejectsMissingSuccessEnvelopes(string body)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddRawResponse(HttpMethod.Get, "/documents/doc", body);
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        await Assert.ThrowsAsync<SerializationException>(() => new DocumentResource(http).GetAsync("doc"));
    }

    [Fact]
    public async Task MissingScopeWithoutChallenge_PreservesTheApiMessageAndCode()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/scheduled-sends",
            new { message = "Requires documents:write", code = "InsufficientScope" }, HttpStatusCode.Forbidden);
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var error = await Assert.ThrowsAsync<ApiException>(() => new ScheduledSendResource(http, "acc").ListAsync());
        error.StatusCode.Should().Be(403);
        error.Code.Should().Be("InsufficientScope");
        error.ApiMessage.Should().Be("Requires documents:write");
    }

    [Fact]
    public async Task DeletionRestrictions_PreserveTheTopLevelBlockers()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Delete, "/accounts/acc", new
        {
            status = 400,
            message = "Cannot delete while restrictions are active.",
            data = (object?)null,
            restrictions = new[] { new { code = "ActivePaidSubscription", account_ids = new[] { "acc" } } },
        }, HttpStatusCode.BadRequest);
        var resource = new AccountResource(FakeHttpMessageHandler.CreateClient(handler), "acc");
        var exception = (await ((Func<Task>)(() => resource.DeleteAsync())).Should().ThrowAsync<ApiException>()).Which;
        exception.Details!.Value.GetProperty("restrictions")[0].GetProperty("code").GetString()
            .Should().Be("ActivePaidSubscription");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(302)]
    public async Task SuccessEnvelope_RejectsNonSuccessStatus(int status)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1", new { status, data = new { id = "doc-1" } });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");
        await ((Func<Task>)(() => resource.GetAsync("doc-1"))).Should().ThrowAsync<SerializationException>();
    }

    [Theory]
    [InlineData("../users/api-keys", "..%2Fusers%2Fapi-keys")]
    [InlineData("doc?force=true", "doc%3Fforce%3Dtrue")]
    [InlineData("doc#fragment", "doc%23fragment")]
    public async Task DestructiveRoute_EncodesDocumentIdAsOnePathSegment(
        string documentId,
        string encodedDocumentId)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(
            HttpMethod.Delete,
            "/documents/",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await resource.DeleteAsync(documentId);

        var uri = handler.Requests.Should().ContainSingle().Subject.RequestUri!;
        uri.AbsolutePath.Should().EndWith($"/documents/{encodedDocumentId}");
        uri.Query.Should().BeEmpty();
        uri.Fragment.Should().BeEmpty();
        uri.AbsolutePath.Should().NotBe("/v1/users/api-keys");
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public async Task DestructiveRoute_RejectsDotSegmentsBeforeSending(string documentId)
    {
        var handler = new FakeHttpMessageHandler();
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.DeleteAsync(documentId)))
            .Should().ThrowAsync<ValidationException>();

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task SuccessEnvelope_RequiresIntegerStatus()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1", new
        {
            status = "200",
            message = "",
            data = new { id = "doc-1", status = "metadata_ready" },
        });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.GetAsync("doc-1")))
            .Should().ThrowAsync<SerializationException>();
    }

    [Fact]
    public async Task SuccessEnvelope_RequiresStatus()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1", new
        {
            message = "",
            data = new { id = "doc-1", status = "metadata_ready" },
        });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.GetAsync("doc-1")))
            .Should().ThrowAsync<SerializationException>();
    }

    [Fact]
    public async Task ListBody_RequiresNonNullData()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/statuses",
            new { status = 200, message = "", data = (object?)null });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.ListStatusesAsync()))
            .Should().ThrowAsync<SerializationException>();
    }

    [Fact]
    public async Task PaginatedList_RequiresData()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/documents",
            new { status = 200, message = "" });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.ListAsync()))
            .Should().ThrowAsync<SerializationException>();
    }

    [Fact]
    public async Task VoidSuccessEnvelope_MayOmitData()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Delete, "/documents/doc-1",
            new { status = 200, message = "Deleted" });
        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await resource.DeleteAsync("doc-1");
    }

    [Fact]
    public async Task RequiredResponseData_CannotBeNull()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            new { status = 200, message = "", data = (object?)null });

        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");

        await ((Func<Task>)(() => resource.GetAsync("doc-1")))
            .Should().ThrowAsync<SerializationException>();
    }

    [Fact]
    public async Task HttpFailure_WinsOverIncorrectEnvelopeStatusAndPreservesDetails()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(
            HttpMethod.Get,
            "/documents/doc-1",
            new
            {
                status = 200,
                message = "Deletion blocked",
                data = new { restrictions = new[] { "active documents" } },
            },
            HttpStatusCode.InternalServerError);

        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");
        var exception = (await ((Func<Task>)(() => resource.GetAsync("doc-1")))
            .Should().ThrowAsync<ApiException>()).Which;

        exception.StatusCode.Should().Be(500);
        exception.Details!.Value.GetProperty("restrictions")[0].GetString()
            .Should().Be("active documents");
    }

    [Fact]
    public async Task BinaryEndpoint_RecognizesJsonErrorEnvelopeOnHttpSuccess()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1/download/original",
            new { status = 404, message = "Artifact not found", data = (object?)null });

        var resource = new DocumentResource(FakeHttpMessageHandler.CreateClient(handler), "acc");
        var exception = (await ((Func<Task>)(() => resource.DownloadAsync("doc-1", "original")))
            .Should().ThrowAsync<ApiException>()).Which;

        exception.StatusCode.Should().Be(404);
    }
}
