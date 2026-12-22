using System.Net;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Tests.Helpers;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class DocumentRetentionTests
{
    private static AssinafyClient Client(FakeHttpMessageHandler handler) =>
        new(new AssinafyClientOptions { ApiKey = "example-key", AccountId = "acc" }, FakeHttpMessageHandler.CreateClient(handler));

    [Theory]
    [InlineData("P3M")]
    [InlineData("P6M")]
    [InlineData("P12M")]
    [InlineData("P24M")]
    [InlineData("P60M")]
    [InlineData(null)]
    public async Task Setting_AlwaysSendsPeriodEvenWhenTurningOff(string? period)
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/accounts/team%2F1/document-retention";
        handler.AddJsonResponse(HttpMethod.Get, path, FakeHttpMessageHandler.ApiOk(new { period = "P6M" }));
        handler.AddJsonResponse(HttpMethod.Put, path, FakeHttpMessageHandler.ApiOk(new { period }));
        using var client = Client(handler);
        Assert.Equal("P6M", (await client.Accounts.GetDocumentRetentionAsync("team/1")).Period);
        Assert.Equal(period, (await client.Accounts.SetDocumentRetentionAsync(period, "team/1")).Period);
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal(path, r.RequestUri!.PathAndQuery);
            Assert.True(r.Headers.Contains("X-Api-Key"));
        });
        Assert.Empty(handler.RequestBodies[0]);
        Assert.Equal(period is null ? """{"period":null}""" : $"{{\"period\":\"{period}\"}}", handler.RequestBodies[1]);
    }

    [Fact]
    public async Task Owner_ReadsKeepsListsAndRestoresDocuments()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/documents/d%2F1/retention";
        const string hidden = "/v1/accounts/acc/document-retention/hidden";
        var kept = FakeHttpMessageHandler.ApiOk(new { deletes_on = (string?)null, kept = true });
        handler.AddJsonResponse(HttpMethod.Get, path, FakeHttpMessageHandler.ApiOk(new { deletes_on = "2027-01-08", kept = false }));
        handler.AddJsonResponse(HttpMethod.Put, path + "/keep", kept);
        handler.AddJsonResponse(HttpMethod.Get, hidden, FakeHttpMessageHandler.ApiOk(new[]
        {
            new { id = "d/2", name = (string?)null, hidden_on = "2027-01-08", erases_on = "2027-02-07" },
        }), headers: new Dictionary<string, string> { ["X-Pagination-Total-Count"] = "11" });
        handler.AddJsonResponse(HttpMethod.Put, hidden + "/d%2F2/restore", kept);
        using var client = Client(handler);

        Assert.Equal(new DateOnly(2027, 1, 8), (await client.Documents.GetRetentionAsync("d/1")).DeletesOn);
        Assert.True((await client.Documents.KeepAsync("d/1")).Kept);
        var page = await client.Accounts.ListHiddenDocumentsAsync(2, 10);
        Assert.Equal(11, page.Meta!.Total);
        var document = Assert.Single(page.Data);
        Assert.Null(document.Name);
        Assert.Equal(document.HiddenOn.AddDays(30), document.ErasesOn);
        var restored = await client.Accounts.RestoreHiddenDocumentAsync(document.Id);
        Assert.True(restored.Kept);
        Assert.Null(restored.DeletesOn);
        Assert.Equal([path, path + "/keep", hidden + "?page=2&per-page=10", hidden + "/d%2F2/restore"],
            handler.Requests.Select(r => r.RequestUri!.PathAndQuery));
        Assert.All(handler.RequestBodies, Assert.Empty);
        Assert.All(handler.Requests, r => Assert.True(r.Headers.Contains("X-Api-Key")));
    }

    [Fact]
    public async Task ErasedDocument_RemainsVerifiableButCannotBeRestored()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/hidden/doc/restore", new { status = 410 }, HttpStatusCode.Gone);
        handler.AddJsonResponse(HttpMethod.Get, "/documents/hash/verify",
            FakeHttpMessageHandler.ApiOk(new { is_valid = true, erased_at = "2027-02-07T05:00:00Z" }));
        using var client = Client(handler);
        var error = await Assert.ThrowsAsync<ApiException>(() => client.Accounts.RestoreHiddenDocumentAsync("doc"));
        Assert.Equal(410, error.StatusCode);
        var result = await client.Documents.VerifyAsync("hash");
        Assert.True(result.IsValid);
        Assert.Equal("2027-02-07T05:00:00Z", result.ErasedAt);
        Assert.False(handler.Requests.Last().Headers.Contains("X-Api-Key"));
    }

    [Fact]
    public async Task InvalidPeriodOrPath_DoesNotSend()
    {
        var handler = new FakeHttpMessageHandler();
        using var client = Client(handler);
        await Assert.ThrowsAsync<ValidationException>(() => client.Accounts.SetDocumentRetentionAsync("P1Y"));
        await Assert.ThrowsAsync<ValidationException>(() => client.Documents.KeepAsync(".."));
        await Assert.ThrowsAsync<ValidationException>(() => client.Accounts.RestoreHiddenDocumentAsync(" "));
        Assert.Empty(handler.Requests);
    }
}
