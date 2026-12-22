using System.Net;
using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Tests.Helpers;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class SignerWorkflowTests
{
    private static AssinafyClient Client(FakeHttpMessageHandler handler) =>
        new(new AssinafyClientOptions { Token = "example-token", AccountId = "acc" }, FakeHttpMessageHandler.CreateClient(handler));

    [Fact]
    public async Task EstimateAndCreate_UseTheSameReviewersAndHandoffFlag()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/documents/doc/assignments";
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(new { id = "a" }));
        handler.AddJsonResponse(HttpMethod.Post, path + "/estimate-cost", FakeHttpMessageHandler.ApiOk(new { total_credits = 0.45 }));
        using var client = Client(handler);
        var request = new CreateAssignmentRequest
        {
            SignerIds = ["s"],
            Approvers = [new() { Id = "first" }, new() { Id = "second", VerificationMethod = SignerChannels.Whatsapp }],
            AllowHandoff = true,
            MaxTotalCredits = 0.45m,
        };
        Assert.Equal(0.45m, (await client.Assignments.EstimateCostAsync("doc", request)).TotalCredits);
        Assert.Equal("a", (await client.Assignments.CreateAsync("doc", request)).Id);
        Assert.Equal([path + "/estimate-cost", path], handler.Requests.Select(r => r.RequestUri!.PathAndQuery));
        Assert.All(handler.RequestBodies, body =>
        {
            using var json = JsonDocument.Parse(body);
            Assert.True(json.RootElement.GetProperty("allow_handoff").GetBoolean());
            Assert.Equal("""[{"id":"first"},{"id":"second","verification_method":"Whatsapp"}]""",
                json.RootElement.GetProperty("approvers").GetRawText());
        });
    }

    [Fact]
    public async Task VerifiedParticipant_UsesOnlyEscapedCodeAndDeclaresScrollingInBody()
    {
        var handler = new FakeHttpMessageHandler();
        const string query = "?signer-access-code=a%2Bb%26c";
        handler.AddJsonResponse(HttpMethod.Get, "/workflow", FakeHttpMessageHandler.ApiOk(new { role = "approver", handoff = (object?)null }));
        handler.AddJsonResponse(HttpMethod.Post, "/approve", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        handler.AddJsonResponse(HttpMethod.Get, "/s/documents", FakeHttpMessageHandler.ApiOk(new[] { new { id = "doc", is_readable = false } }));
        using var client = Client(handler);
        var workflow = await client.Signing.GetWorkflowAsync("a+b&c");
        Assert.Equal("approver", workflow.Role);
        Assert.Null(workflow.Handoff);
        await client.Signing.ApproveAsync("a+b&c", scrolledToEnd: true);
        var doc = Assert.Single((await client.Signing.ListDocumentsAsync("s", "a+b&c")).Data);
        Assert.False(doc.IsReadable);
        Assert.Null(doc.AwaitingCertification);
        Assert.Equal(["/v1/signers/workflow" + query, "/v1/signers/approve" + query, "/v1/signers/s/documents" + query],
            handler.Requests.Select(r => r.RequestUri!.PathAndQuery));
        Assert.Equal(["", """{"scrolled_to_end":true}""", ""], handler.RequestBodies);
        Assert.All(handler.Requests, r => Assert.Null(r.Headers.Authorization));
    }

    [Fact]
    public async Task Handoff_PreservesScopeAndChannelsWithoutWorkspaceCredential()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/workflow", FakeHttpMessageHandler.ApiOk(new { role = "signer", handoff = new { document_ids = new[] { "b", "a" } } }));
        handler.AddJsonResponse(HttpMethod.Post, "/handoff", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        using var client = Client(handler);
        var workflow = await client.Signing.GetWorkflowAsync("code");
        await client.Signing.HandoffAsync("code", new()
        {
            DocumentIds = workflow.Handoff!.Value.GetProperty("document_ids").Deserialize<string[]>()!,
            FullName = "New Signer",
            Reason = "Delegated",
            Email = "new@example.com",
            WhatsAppPhoneNumber = "+5511999999999",
        });
        Assert.Equal("/v1/signers/handoff?signer-access-code=code", handler.Requests[1].RequestUri!.PathAndQuery);
        Assert.Null(handler.Requests[1].Headers.Authorization);
        using var body = JsonDocument.Parse(handler.RequestBodies[1]);
        var data = body.RootElement;
        Assert.Equal("""["b","a"]""", data.GetProperty("document_ids").GetRawText());
        Assert.Equal("New Signer", data.GetProperty("full_name").GetString());
        Assert.Equal("Delegated", data.GetProperty("reason").GetString());
        Assert.Equal("new@example.com", data.GetProperty("email").GetString());
        Assert.Equal("+5511999999999", data.GetProperty("whatsapp_phone_number").GetString());
    }

    [Fact]
    public async Task Replacement_PreservesPreviewOrderCeilingAndConflictWithoutReplay()
    {
        const string path = "/v1/documents/d%2F1/signers/s%2F1/replacement";
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, path, FakeHttpMessageHandler.ApiOk(new { document_ids = new[] { "d/1", "b" }, total_credits = 0 }));
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(new { replaced = true }));
        using var client = Client(handler);
        var preview = await client.Assignments.PreviewReplacementAsync("d/1", "s/1");
        var request = new ReplaceSignerRequest
        {
            SignerId = "other",
            Reason = "New contact",
            MaxTotalCredits = 0,
            DocumentIds = preview.GetProperty("document_ids").Deserialize<string[]>()!,
        };
        Assert.True((await client.Assignments.ReplaceSignerAsync("d/1", "s/1", request)).GetProperty("replaced").GetBoolean());
        handler.AddJsonResponse(HttpMethod.Post, path, new { status = 409 }, HttpStatusCode.Conflict);
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Assignments.ReplaceSignerAsync("d/1", "s/1", request));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal(path, r.RequestUri!.PathAndQuery);
            Assert.Equal("Bearer", r.Headers.Authorization!.Scheme);
        });
        Assert.Empty(handler.RequestBodies[0]);
        Assert.Equal("""{"document_ids":["d/1","b"],"signer_id":"other","reason":"New contact","max_total_credits":0}""", handler.RequestBodies[1]);
    }

    [Fact]
    public async Task InvalidWorkflowInputs_FailBeforeTransport()
    {
        var handler = new FakeHttpMessageHandler();
        using var client = Client(handler);
        var handoff = new SignerHandoffRequest { DocumentIds = ["doc"], Reason = "Transfer", FullName = "New", Email = "new@example.com" };
        await Assert.ThrowsAsync<ValidationException>(() => client.Signing.GetWorkflowAsync(" "));
        await Assert.ThrowsAsync<ValidationException>(() => client.Signing.ApproveAsync(null!));
        await Assert.ThrowsAsync<ValidationException>(() => client.Signing.HandoffAsync("", handoff));
        handoff.Email = null;
        await Assert.ThrowsAsync<ValidationException>(() => client.Signing.HandoffAsync("code", handoff));
        var replacement = new ReplaceSignerRequest { SignerId = "s", DocumentIds = ["doc"], Reason = "Transfer", MaxTotalCredits = -1 };
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.ReplaceSignerAsync("doc", "old", replacement));
        replacement.MaxTotalCredits = 0;
        replacement.Reason = new string('a', 256);
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.ReplaceSignerAsync("doc", "old", replacement));
        replacement.Reason = "Transfer";
        replacement.DocumentIds = [" "];
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.ReplaceSignerAsync("doc", "old", replacement));
        var request = new CreateAssignmentRequest { SignerIds = ["s"], Approvers = [new() { Id = "a" }, new() { Id = "A " }] };
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.EstimateCostAsync("doc", request));
        request.Approvers = [new() { Id = "a", VerificationMethod = SignerChannels.DigitalCertificate }];
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", request));
        Assert.Empty(handler.Requests);
    }
}
