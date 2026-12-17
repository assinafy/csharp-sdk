using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class TeamResourceTests
{
    private readonly FakeHttpMessageHandler _handler = new();

    private AssinafyClient Client() => new(new AssinafyClientOptions { AccountId = "acc", ApiKey = "example-key" },
        FakeHttpMessageHandler.CreateClient(_handler));

    [Fact]
    public async Task TeamLifecycle_PreservesScopeAndPartialUpdates()
    {
        using var client = Client();
        const string path = "/v1/accounts/acc/teams";
        var team = new { resource = "team", id = "legal", name = "Legal", visibility = "sender", member_ids = new[] { "owner" } };
        _handler.AddJsonResponse(HttpMethod.Get, path, FakeHttpMessageHandler.ApiOk(new[] { team }));
        _handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(team));
        _handler.AddJsonResponse(HttpMethod.Put, path + "/legal", FakeHttpMessageHandler.ApiOk(team));
        _handler.AddJsonResponse(HttpMethod.Put, path + "/legal/move", FakeHttpMessageHandler.ApiOk(new { documents = 2, envelopes = 1, templates = 3 }));

        (await client.Teams.ListAsync()).Single().MemberIds.Should().Equal("owner");
        var created = await client.Teams.CreateAsync(new() { Name = "Legal" });
        created.Id.Should().Be("legal");
        created.Resource.Should().Be("team");
        (await client.Teams.UpdateAsync("legal", new() { Visibility = "sender" })).Visibility.Should().Be("sender");
        var moved = await client.Teams.MoveAsync("legal", null);
        moved.Documents.Should().Be(2);
        moved.Templates.Should().Be(3);
        (await client.Teams.MoveAsync("legal", "other")).Envelopes.Should().Be(1);

        _handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(path, path, path + "/legal",
            path + "/legal/move", path + "/legal/move");
        _handler.RequestBodies.Should().Equal("", """{"name":"Legal"}""", """{"visibility":"sender"}""",
            """{"team_id":null}""", """{"team_id":"other"}""");
        _handler.Requests.Should().OnlyContain(r => r.Headers.Contains("X-Api-Key"));
    }

    [Theory]
    [InlineData(false, null, "")]
    [InlineData(true, null, "?team_id=")]
    [InlineData(true, "a/b&c", "?team_id=a%2Fb%26c")]
    public async Task Delete_DistinguishesEmptyTeamFromExplicitMove(bool move, string? destination, string query)
    {
        using var client = Client();
        var path = "/v1/accounts/a%2Fb/teams/t%2Fx" + query;
        _handler.AddJsonResponse(HttpMethod.Delete, path, FakeHttpMessageHandler.ApiOk(new { deleted = true }));
        var result = move ? await client.Teams.MoveAndDeleteAsync("t/x", destination, "a/b")
            : await client.Teams.DeleteAsync("t/x", "a/b");
        result.Deleted.Should().BeTrue();
        _handler.Requests.Single().RequestUri!.PathAndQuery.Should().Be(path);
        _handler.RequestBodies.Single().Should().BeEmpty();
    }

    [Fact]
    public async Task Members_UseUserIdsAndPreserveExplicitFalseForExistingCredentials()
    {
        using var client = Client();
        const string members = "/v1/accounts/acc/teams/t/members";
        const string credentials = "/v1/accounts/acc/members/u%2F1/credentials";
        var reach = new { user_id = "u/1", api_key = false, oauth_grants = new[] { new { id = "grant", client = (string?)null, workspace_wide = true } } };
        _handler.AddJsonResponse(HttpMethod.Post, members, FakeHttpMessageHandler.ApiOk(new { team = new { id = "t" }, credentials = new[] { reach } }));
        _handler.AddJsonResponse(HttpMethod.Get, credentials, FakeHttpMessageHandler.ApiOk(reach));
        _handler.AddJsonResponse(HttpMethod.Put, credentials, FakeHttpMessageHandler.ApiOk(reach));
        _handler.AddJsonResponse(HttpMethod.Delete, members + "/u%2F1", FakeHttpMessageHandler.ApiOk(new { id = "t" }));

        (await client.Teams.AddMembersAsync("t", ["u/1"])).Credentials.Single().UserId.Should().Be("u/1");
        (await client.Teams.GetCredentialReachAsync("u/1")).OAuthGrants.Single().WorkspaceWide.Should().BeTrue();
        var result = await client.Teams.UpdateCredentialReachAsync("u/1", new()
        {
            ApiKeyWorkspaceWide = false,
            OAuthGrants = new Dictionary<string, bool> { ["grant"] = true },
        });
        result.ApiKeyWorkspaceWide.Should().BeFalse();
        (await client.Teams.RemoveMemberAsync("t", "u/1")).Id.Should().Be("t");
        _handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(members, credentials, credentials, members + "/u%2F1");
        _handler.RequestBodies.Should().Equal("""{"user_ids":["u/1"]}""", "",
            """{"api_key":false,"oauth_grants":{"grant":true}}""", "");
    }

    [Fact]
    public async Task Filing_UsesMultipartForUploadAndJsonForTemplatesDocumentsAndEnvelopes()
    {
        using var client = Client();
        const string upload = "/v1/accounts/acc/documents";
        const string template = "/v1/accounts/acc/templates/t/documents";
        const string document = "/v1/documents/d%2F1/team";
        const string envelope = "/v1/accounts/acc/envelopes/e%2F1/team";
        var response = FakeHttpMessageHandler.ApiOk(new { id = "d", team_id = "legal" });
        _handler.AddJsonResponse(HttpMethod.Post, upload, response);
        _handler.AddJsonResponse(HttpMethod.Post, template, response);
        _handler.AddJsonResponse(HttpMethod.Put, document, FakeHttpMessageHandler.ApiOk(new { id = "d", team_id = (string?)null }));
        _handler.AddJsonResponse(HttpMethod.Put, envelope, response);
        using var pdf = new MemoryStream([1, 2, 3]);
        (await client.Documents.UploadToTeamAsync(pdf, "file.pdf", "legal")).TeamId.Should().Be("legal");
        pdf.CanRead.Should().BeTrue();
        await client.Documents.CreateFromTemplateAsync("t", [new() { Id = "s", RoleId = "r" }], new() { TeamId = "legal" });
        (await client.Documents.SetTeamAsync("d/1", null)).TeamId.Should().BeNull();
        (await client.Envelopes.SetTeamAsync("e/1", "legal")).TeamId.Should().Be("legal");

        _handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(upload, template, document, envelope);
        _handler.RequestBodies[0].Should().Contain("team_id").And.Contain("legal");
        using var body = JsonDocument.Parse(_handler.RequestBodies[1]);
        body.RootElement.GetProperty("team_id").GetString().Should().Be("legal");
        _handler.RequestBodies[2].Should().Be("""{"team_id":null}""");
        _handler.RequestBodies[3].Should().Be("""{"team_id":"legal"}""");
    }

    [Fact]
    public async Task InvalidTeamInputs_DoNotSendRequestsOrClearVisibility()
    {
        using var client = Client();
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.MoveAndDeleteAsync("team", ""));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.MoveAsync("team", " "));
        await Assert.ThrowsAsync<ValidationException>(() => client.Documents.SetTeamAsync("doc", ""));
        await Assert.ThrowsAsync<ValidationException>(() => client.Envelopes.SetTeamAsync("env", " "));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.AddMembersAsync("team", [""]));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.UpdateCredentialReachAsync("user", new()));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.CreateAsync(new() { Name = new string('a', 65) }));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.UpdateAsync("team", new() { Visibility = "public" }));
        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.RemoveMemberAsync("team", ".."));
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("legal", """{"team_id":"legal"}""")]
    [InlineData(null, """{"team_id":null}""")]
    public async Task TemplateTeam_PreservesExplicitNullAndRejectsWhitespace(string? team, string body)
    {
        using var client = Client();
        const string path = "/v1/accounts/acc/templates/t%2F1/team";
        _handler.AddJsonResponse(HttpMethod.Put, path, FakeHttpMessageHandler.ApiOk(new { id = "t/1", team_id = team }));
        (await client.Templates.SetTeamAsync("t/1", team)).TeamId.Should().Be(team);
        await Assert.ThrowsAsync<ValidationException>(() => client.Templates.SetTeamAsync("t/1", " "));
        _handler.Requests.Single().RequestUri!.PathAndQuery.Should().Be(path);
        _handler.RequestBodies.Single().Should().Be(body);
    }
}
