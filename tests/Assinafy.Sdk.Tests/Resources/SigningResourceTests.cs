using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class SigningResourceTests
{
    private static SigningResource CreateResource(FakeHttpMessageHandler handler)
        => new(FakeHttpMessageHandler.CreateClient(handler));

    private static SigningResource CreateResourceWithWorkspaceKey(FakeHttpMessageHandler handler)
        => new(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "must-not-leak"));

    [Fact]
    public async Task Get_AddsSignerAccessCodeWithoutUserCredentials()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "signer-access-code=access",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", name = "contract.pdf", status = "pending_signature", created_at = "2026-01-01", updated_at = "2026-01-01" }));

        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "must-not-leak"));
        var result = await resource.GetAsync("access");

        result.Id.Should().Be("doc-1");
        handler.Requests.Should().Contain(r => r.RequestUri!.PathAndQuery.Contains("/sign?signer-access-code=access"));
        handler.Requests.Single().Headers.Contains("X-Api-Key").Should().BeFalse();
    }

    [Fact]
    public async Task Sign_PostsCollectValues()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments/asg-1",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        var resource = CreateResourceWithWorkspaceKey(handler);
        await resource.SignAsync(
            "doc-1",
            "asg-1",
            "access",
            [new SignAssignmentValue { ItemId = "item", FieldId = "field", PageId = "page", Value = "value" }]);

        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1/assignments/asg-1?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
        var body = JsonDocument.Parse(handler.RequestBodies.Last(b => b.Length > 0));
        body.RootElement[0].GetProperty("itemId").GetString().Should().Be("item");
        body.RootElement[0].GetProperty("fieldId").GetString().Should().Be("field");
        body.RootElement[0].GetProperty("pageId").GetString().Should().Be("page");
        body.RootElement[0].GetProperty("value").GetString().Should().Be("value");
        body.RootElement[0].Deserialize<SignAssignmentValue>()!.Value.Should().Be("value");
    }

    [Fact]
    public async Task Sign_PreservesCheckboxNumberAndEmptyOptionalItems()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/documents/d/assignments/a?signer-access-code=code";
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        var resource = CreateResourceWithWorkspaceKey(handler);
        SignAssignmentValue[] items =
        [
            new() { ItemId = "1", FieldId = "f", PageId = "p", CheckboxValue = false },
            new() { ItemId = "2", FieldId = "g", PageId = "p", NumberValue = 12.75m },
            new() { ItemId = "3", FieldId = "h", PageId = "p" },
        ];
        await resource.SignAsync("d", "a", "code", items);
        var sent = handler.Requests.Single();
        sent.RequestUri!.PathAndQuery.Should().Be(path);
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement[0].GetProperty("value").GetBoolean().Should().BeFalse();
        body.RootElement[1].GetProperty("value").GetDecimal().Should().Be(12.75m);
        body.RootElement[2].TryGetProperty("value", out _).Should().BeFalse();

        var parsed = body.RootElement.Deserialize<SignAssignmentValue[]>()!;
        parsed[0].CheckboxValue.Should().BeFalse();
        parsed[1].NumberValue.Should().Be(12.75m);
        parsed[2].Value.Should().BeNull();

        items[0].Value = "false";
        await Assert.ThrowsAsync<ValidationException>(() => resource.SignAsync("d", "a", "code", items));
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task CertificateSigning_UsesSignerCodeInQueryAndBodyWithoutUserCredentials()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/signers/certificate/start?signer-access-code=access",
            FakeHttpMessageHandler.ApiOk(new { token = "pki-token" }));
        handler.AddJsonResponse(HttpMethod.Post, "/signers/certificate/complete?signer-access-code=access",
            FakeHttpMessageHandler.ApiOk(new { signerName = "Certificate Signer" }));
        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "must-not-leak"));

        var started = await resource.StartCertificateAsync("access");
        var completed = await resource.CompleteCertificateAsync("access", started.Token);

        started.Token.Should().Be("pki-token");
        completed.SignerName.Should().Be("Certificate Signer");
        handler.Requests.Should().OnlyContain(request => !request.Headers.Contains("X-Api-Key"));
        handler.Requests[0].RequestUri!.PathAndQuery.Should().Be(
            "/v1/signers/certificate/start?signer-access-code=access");
        handler.Requests[1].RequestUri!.PathAndQuery.Should().Be(
            "/v1/signers/certificate/complete?signer-access-code=access");

        using var startBody = JsonDocument.Parse(handler.RequestBodies[0]);
        startBody.RootElement.EnumerateObject().Should().ContainSingle();
        startBody.RootElement.GetProperty("signer-access-code").GetString().Should().Be("access");

        using var completeBody = JsonDocument.Parse(handler.RequestBodies[1]);
        completeBody.RootElement.EnumerateObject().Should().HaveCount(2);
        completeBody.RootElement.GetProperty("signer-access-code").GetString().Should().Be("access");
        completeBody.RootElement.GetProperty("token").GetString().Should().Be("pki-token");
    }

    [Fact]
    public async Task Decline_UsesRejectEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/reject?signer-access-code=access",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        var resource = CreateResourceWithWorkspaceKey(handler);
        await resource.DeclineAsync("doc-1", "asg-1", "access", "No");

        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Put);
        sent.RequestUri!.PathAndQuery.Should().Be(
            "/v1/documents/doc-1/assignments/asg-1/reject?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.EnumerateObject().Should().ContainSingle();
        body.RootElement.GetProperty("decline_reason").GetString().Should().Be("No");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetCurrentDocument_UsesSignerCodeWithoutUserCredentials(bool withEnvelope)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/signers/signer-1/document",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", name = "contract.pdf", status = "pending_signature" }));
        var resource = CreateResourceWithWorkspaceKey(handler);

        var result = withEnvelope
            ? await resource.GetCurrentDocumentWithEnvelopeAsync("signer-1", "access")
            : await resource.GetCurrentDocumentAsync("signer-1", "access");

        result.Id.Should().Be("doc-1");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri!.PathAndQuery.Should().Be(withEnvelope
            ? "/v1/signers/signer-1/document?signer-access-code=access&expand=envelope"
            : "/v1/signers/signer-1/document?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
    }

    [Fact]
    public async Task SignMultiple_PutsDocumentIdsWithSignerCodeAndNoUserCredentials()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/signers/documents/sign-multiple",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        await CreateResourceWithWorkspaceKey(handler).SignMultipleAsync("access", ["doc-1", "doc-2"]);

        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Put);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/signers/documents/sign-multiple?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.EnumerateObject().Should().ContainSingle();
        body.RootElement.GetProperty("document_ids").EnumerateArray().Select(id => id.GetString())
            .Should().Equal("doc-1", "doc-2");
    }

    [Fact]
    public async Task DeclineMultiple_PutsDocumentIdsAndReasonWithSignerCodeAndNoUserCredentials()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/signers/documents/decline-multiple",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        await CreateResourceWithWorkspaceKey(handler).DeclineMultipleAsync("access", ["doc-1", "doc-2"], "Wrong terms");

        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Put);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/signers/documents/decline-multiple?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().BeFalse();
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.EnumerateObject().Should().HaveCount(2);
        body.RootElement.GetProperty("document_ids").EnumerateArray().Select(id => id.GetString())
            .Should().Equal("doc-1", "doc-2");
        body.RootElement.GetProperty("decline_reason").GetString().Should().Be("Wrong terms");
    }

    [Fact]
    public async Task ListDocuments_PreservesExplicitLegacyFilters()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/signers/signer-1/documents",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        var resource = CreateResource(handler);
        await resource.ListDocumentsAsync(
            "signer-1",
            "access",
            new SignerDocumentListParams
            {
                Status = "pending_signature",
                Method = "virtual",
                Search = "ignored",
                Sort = "name",
                Page = 2,
                PerPage = 50,
            });

        var query = handler.Requests.Single().RequestUri!.Query;
        query.Should().Contain("signer-access-code=access");
        query.Should().Contain("page=2");
        query.Should().Contain("per-page=50");
        query.Should().Contain("status=pending_signature");
        query.Should().Contain("method=virtual");
        query.Should().Contain("search=ignored");
        query.Should().Contain("sort=name");
    }

    [Fact]
    public async Task SearchDocuments_PreservesExplicitLegacyFiltersAndPagination()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/signers/signer-1/documents/search",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        await CreateResource(handler).SearchDocumentsAsync(
            "signer-1",
            "access",
            new SignerDocumentListParams
            {
                Search = "contract",
                Status = "pending_signature",
                Page = 2,
            });

        var query = handler.Requests.Single().RequestUri!.Query;
        query.Should().Contain("signer-access-code=access");
        query.Should().Contain("search=contract");
        query.Should().Contain("status=pending_signature");
        query.Should().Contain("page=2");
    }

    [Fact]
    public async Task DownloadOverloads_PreservePublicRouteAndForwardAnExplicitSignerCredential()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddRawResponse(
            HttpMethod.Get,
            "/signers/signer-1/documents/doc-1/download/pades",
            "pdf");
        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "must-not-leak"));

#pragma warning disable CS0618 // Compatibility overloads must remain operational.
        var result = await resource.DownloadPublicAsync(
            "signer-1",
            "doc-1",
            artifactName: DocumentArtifactNames.Pades);
        var legacyResult = await resource.DownloadAsync(
            "signer-1",
            "doc-1",
            signerAccessCode: "access",
            artifactName: DocumentArtifactNames.Pades);
#pragma warning restore CS0618

        result.Should().NotBeEmpty();
        legacyResult.Should().Equal(result);
        handler.Requests.Should().HaveCount(2);
        handler.Requests[0].RequestUri!.PathAndQuery.Should().Be("/v1/signers/signer-1/documents/doc-1/download/pades");
        handler.Requests[1].RequestUri!.PathAndQuery.Should().Be("/v1/signers/signer-1/documents/doc-1/download/pades?signer-access-code=access");
        handler.Requests.Should().OnlyContain(sent => !sent.Headers.Contains("X-Api-Key"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignerDocuments_AsWorkspace_SendWorkspaceCredentialAndNoAccessCode(bool search)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/signers/signer-1/documents",
            FakeHttpMessageHandler.ApiOk(new[] { new { id = "doc-1", name = "c", status = "pending_signature" } }));
        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "key"));

        var parameters = new SignerDocumentListParams { Search = "c", Page = 1 };
        var result = search
            ? await resource.SearchDocumentsAsWorkspaceAsync("signer-1", parameters)
            : await resource.ListDocumentsAsWorkspaceAsync("signer-1", parameters);

        result.Data.Should().ContainSingle();
        var sent = handler.Requests.Single();
        sent.RequestUri!.AbsolutePath.Should().Be(search
            ? "/v1/signers/signer-1/documents/search"
            : "/v1/signers/signer-1/documents");
        sent.RequestUri.Query.Should().NotContain("signer-access-code");
        sent.Headers.Contains("X-Api-Key").Should().BeTrue();
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(false, " ")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public async Task SignerDocuments_WithAccessCode_RejectMissingCodeInsteadOfUsingWorkspaceCredentials(bool search, string? code)
    {
        var handler = new FakeHttpMessageHandler();
        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "key"));

        Func<Task> act = search
            ? () => resource.SearchDocumentsAsync("signer-1", code!)
            : () => resource.ListDocumentsAsync("signer-1", code!);

        await act.Should().ThrowAsync<Assinafy.Sdk.Exceptions.ValidationException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task SignerDocuments_WithAccessCode_NeverSendWorkspaceCredential()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/signers/signer-1/documents",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        var resource = new SigningResource(
            FakeHttpMessageHandler.CreateClient(handler),
            request => request.Headers.Add("X-Api-Key", "key"));

        await resource.ListDocumentsAsync("signer-1", "access");
        await resource.SearchDocumentsAsync("signer-1", "access");

        handler.Requests.Should().HaveCount(2).And.OnlyContain(r =>
            !r.Headers.Contains("X-Api-Key") && r.RequestUri!.Query.Contains("signer-access-code=access"));
    }

    [Fact]
    public async Task ScrollDeclaration_IsExplicitAndScopedToSigning()
    {
        var handler = new FakeHttpMessageHandler();
        var resource = CreateResourceWithWorkspaceKey(handler);
        const string query = "?signer-access-code=a%26b";
        const string declared = query + "&scrolled_to_end=true";
        handler.AddJsonResponse(HttpMethod.Get, "/sign", FakeHttpMessageHandler.ApiOk(new { require_scroll_to_end = true }));
        handler.AddJsonResponse(HttpMethod.Post, "/assignments/a", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        handler.AddJsonResponse(HttpMethod.Put, "/sign-multiple", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        handler.AddJsonResponse(HttpMethod.Post, "/certificate/complete", FakeHttpMessageHandler.ApiOk(new { signerName = "Signer" }));

        var document = await resource.GetWithOptionsAsync("a&b", new() { ExpandEnvelope = true, ExpandRequireScrollToEnd = true });
        document.RequireScrollToEnd.Should().BeTrue();
        await resource.SignWithScrollAsync("d", "a", "a&b", [], true);
        await resource.SignMultipleWithScrollAsync("a&b", ["d"], true);
        await resource.CompleteCertificateWithScrollAsync("a&b", "signed", true);
        await resource.SignWithScrollAsync("d", "a", "a&b", [], false);
        handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(
            "/v1/sign" + query + "&expand=envelope%2Crequire_scroll_to_end",
            "/v1/documents/d/assignments/a" + declared,
            "/v1/signers/documents/sign-multiple" + declared,
            "/v1/signers/certificate/complete" + declared,
            "/v1/documents/d/assignments/a" + query);
        handler.Requests.Should().OnlyContain(r => !r.Headers.Contains("X-Api-Key"));
        handler.RequestBodies[1].Should().Be("[]");
        handler.RequestBodies[2].Should().Be("""{"document_ids":["d"]}""");
        using var certificate = JsonDocument.Parse(handler.RequestBodies[3]);
        certificate.RootElement.GetProperty("signer-access-code").GetString().Should().Be("a&b");
        certificate.RootElement.GetProperty("token").GetString().Should().Be("signed");
        certificate.RootElement.TryGetProperty("scrolled_to_end", out _).Should().BeFalse();
    }
}
