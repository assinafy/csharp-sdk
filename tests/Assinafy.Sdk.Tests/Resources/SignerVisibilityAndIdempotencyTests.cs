using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class SignerVisibilityAndIdempotencyTests
{
    private const string Key = "order-42";

    private static (AssinafyClient Client, FakeHttpMessageHandler Handler) Create(HttpMethod method, string path, object data)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(method, path, FakeHttpMessageHandler.ApiOk(data));
        return (new AssinafyClient(new AssinafyClientOptions { ApiKey = "example", AccountId = "acc" },
            FakeHttpMessageHandler.CreateClient(handler)), handler);
    }

    public static TheoryData<string, Func<AssinafyClient, string?, Task>> Creations => new()
    {
        { "/v1/accounts", (c, key) => c.Accounts.CreateAsync(new() { Name = "A", IdempotencyKey = key }) },
        { "/v1/accounts/acc/signers", (c, key) => c.Signers.CreateAsync(new() { FullName = "A", IdempotencyKey = key }) },
        { "/v1/accounts/acc/tags", (c, key) => c.Tags.CreateAsync(new() { Name = "A", IdempotencyKey = key }) },
        { "/v1/accounts/acc/teams", (c, key) => c.Teams.CreateAsync(new() { Name = "A", IdempotencyKey = key }) },
        { "/v1/accounts/acc/fields", (c, key) => c.Fields.CreateAsync(new() { Name = "A", Type = "text", IdempotencyKey = key }) },
        { "/v1/documents/doc/assignments", (c, key) => c.Assignments.CreateAsync("doc", new() { SignerIds = ["s"], IdempotencyKey = key }) },
        { "/v1/accounts/acc/documents", (c, key) => c.Documents.UploadWithOptionsAsync(
            new MemoryStream("%PDF-1.4"u8.ToArray()), "a.pdf", new() { IdempotencyKey = key }) },
    };

    [Theory]
    [MemberData(nameof(Creations))]
    public async Task Creation_SendsTheKeyAsAHeaderOnly(string path, Func<AssinafyClient, string?, Task> create)
    {
        var (client, handler) = Create(HttpMethod.Post, path, new { id = "created" });
        using var _ = client;

        await create(client, Key);
        await create(client, null);
        await Assert.ThrowsAsync<ValidationException>(() => create(client, "two\r\nlines"));

        handler.Requests.Should().HaveCount(2);
        handler.Requests[0].RequestUri!.PathAndQuery.Should().Be(path);
        handler.Requests[0].Headers.GetValues("Idempotency-Key").Should().Equal(Key);
        handler.Requests[1].Headers.Contains("Idempotency-Key").Should().BeFalse();
        handler.RequestBodies[0].Should().NotContain(Key).And.NotContain("idempotency");
    }

    [Fact]
    public async Task IdempotencyKey_IsRejectedWhereTheRouteIgnoresIt()
    {
        var (client, handler) = Create(HttpMethod.Post, "/", new { id = "x" });
        using var _ = client;

        await Assert.ThrowsAsync<ValidationException>(() => client.Teams.UpdateAsync("team", new() { Name = "A", IdempotencyKey = Key }));
        await Assert.ThrowsAsync<ValidationException>(() => client.ScheduledSends.ScheduleAssignmentAsync(
            "doc", new() { SignerIds = ["s"], IdempotencyKey = Key }, DateTimeOffset.UtcNow.AddDays(1)));

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_SendsTeamAndKeyAndKeepsTheStreamOpen()
    {
        var (client, handler) = Create(HttpMethod.Post, "/v1/accounts/acc/documents", new { id = "doc" });
        using var _ = client;
        using var stream = new MemoryStream("%PDF-1.4"u8.ToArray());

        await client.Documents.UploadWithOptionsAsync(stream, "a.pdf", new() { TeamId = "team-1", IdempotencyKey = Key });

        handler.RequestBodies.Single().Should().Contain("name=team_id").And.Contain("team-1");
        stream.CanRead.Should().BeTrue();
    }

    [Fact]
    public async Task Assignment_SendsVisibilityImageAndFieldOverrides()
    {
        var (client, handler) = Create(HttpMethod.Post, "/v1/documents/doc/assignments", new { id = "a" });
        using var _ = client;
        var request = new CreateAssignmentRequest
        {
            Method = AssignmentMethods.Collect,
            Signers = [new SignerRef { Id = "s" }],
            RequireSignatureImage = true,
            HideSigners = true,
            HideSignerCount = true,
            Entries =
            [
                new AssignmentEntry
                {
                    PageId = "p",
                    Fields =
                    [
                        new AssignmentEntryField
                        {
                            SignerId = "s", FieldId = "f", FieldName = "Registration", FieldRequired = false,
                            DisplaySettings = new DisplaySettings { Left = 1, Top = 1, Width = 10, Height = 10, FontSize = 12 },
                        },
                    ],
                },
            ],
        };

        await client.Assignments.CreateAsync("doc", request);
        await client.Assignments.EstimateCostAsync("doc", request);

        using var created = JsonDocument.Parse(handler.RequestBodies[0]);
        created.RootElement.GetProperty("require_signature_image").GetBoolean().Should().BeTrue();
        created.RootElement.GetProperty("hide_signers").GetBoolean().Should().BeTrue();
        created.RootElement.GetProperty("hide_signer_count").GetBoolean().Should().BeTrue();
        var field = created.RootElement.GetProperty("entries")[0].GetProperty("fields")[0];
        field.GetProperty("field_name").GetString().Should().Be("Registration");
        field.GetProperty("field_required").GetBoolean().Should().BeFalse();

        using var estimated = JsonDocument.Parse(handler.RequestBodies[1]);
        estimated.RootElement.GetProperty("hide_signers").GetBoolean().Should().BeTrue();
        estimated.RootElement.TryGetProperty("require_signature_image", out var _).Should().BeFalse();
    }

    [Fact]
    public async Task Envelope_SendsVisibilityOnCreationAndEstimate()
    {
        var (client, handler) = Create(HttpMethod.Post, "/v1/accounts/acc/envelopes", new { id = "e" });
        using var _ = client;
        var request = new CreateEnvelopeRequest
        {
            Name = "Envelope",
            RequireSignatureImage = true,
            HideSigners = true,
            Signers = [new() { Id = "s" }],
            Documents = [new() { Id = "doc", SignerIds = ["s"] }],
        };

        await client.Envelopes.CreateAsync(request);
        await client.Envelopes.EstimateCostAsync(request);

        handler.RequestBodies.Should().AllSatisfy(json =>
            json.Should().Contain("\"require_signature_image\":true").And.Contain("\"hide_signers\":true").And.NotContain("hide_signer_count"));
    }

    [Fact]
    public async Task HidingTheCountAlone_IsRejectedBeforeSending()
    {
        var (client, handler) = Create(HttpMethod.Post, "/", new { id = "x" });
        using var _ = client;
        TemplateSigner[] roles = [new() { RoleId = "r", Id = "s" }];

        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", new() { SignerIds = ["s"], HideSignerCount = true }));
        await Assert.ThrowsAsync<ValidationException>(() => client.Documents.CreateFromTemplateAsync("t", roles, new() { HideSignerCount = true }));
        await Assert.ThrowsAsync<ValidationException>(() => client.Envelopes.CreateAsync(new()
        {
            Name = "E",
            HideSignerCount = true,
            Signers = [new() { Id = "s" }],
            Documents = [new() { Id = "d", SignerIds = ["s"] }],
        }));

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UploadHelper_RejectsInvalidVisibilityBeforeCreatingAnything()
    {
        var (client, handler) = Create(HttpMethod.Post, "/", new { id = "x" });
        using var _ = client;

        foreach (var (hide, method) in new[] { (false, SignerChannels.Email), (true, SignerChannels.DigitalCertificate) })
            await Assert.ThrowsAsync<ValidationException>(() => client.UploadAndRequestSignaturesAsync(new()
            {
                FileStream = new MemoryStream("%PDF-1.4"u8.ToArray()),
                FileName = "a.pdf",
                Signers = [new() { FullName = "A", Email = "a@example.com", VerificationMethod = method }],
                HideSigners = hide,
                HideSignerCount = !hide,
            }));

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ContractRefusals_AreRejectedBeforeSending()
    {
        var (client, handler) = Create(HttpMethod.Post, "/", new { id = "x" });
        using var _ = client;

        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", new()
        {
            HideSigners = true,
            Signers = [new() { Id = "s", VerificationMethod = SignerChannels.DigitalCertificate }],
        }));
        await Assert.ThrowsAsync<ValidationException>(() => client.Signing.ListDocumentsAsync("s", "code", new() { Tags = "t" }));

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Template_SendsTypedEditorValuesAndEstimatesVisibility()
    {
        var (client, handler) = Create(HttpMethod.Post, "/v1/accounts/acc/templates/t/documents", new { id = "doc" });
        using var _ = client;
        TemplateSigner[] roles = [new() { RoleId = "r", Id = "s", Step = 1, Embedded = true }];
        var options = new CreateDocumentFromTemplateOptions
        {
            RequireSignatureImage = true,
            HideSigners = true,
            EditorFields =
            [
                new() { FieldId = "text", Value = "A" },
                new() { FieldId = "number", NumberValue = 12.5m },
                new() { FieldId = "tick", CheckboxValue = true },
            ],
        };

        await client.Documents.CreateFromTemplateAsync("t", roles, options);
        await client.Documents.EstimateCostFromTemplateWithOptionsAsync("t", roles, options);

        handler.RequestBodies[0].Should().Contain(
            """[{"field_id":"text","value":"A"},{"field_id":"number","value":12.5},{"field_id":"tick","value":true}]""")
            .And.Contain("\"require_signature_image\":true").And.Contain("\"hide_signers\":true");
        handler.Requests[1].RequestUri!.PathAndQuery.Should().Be("/v1/accounts/acc/templates/t/documents/estimate-cost");
        handler.RequestBodies[1].Should().Be("""{"signers":[{"role_id":"r","embedded":true,"step":1}],"hide_signers":true}""");
    }

    [Theory]
    [InlineData("text", 1, null)]
    [InlineData(null, null, false)]
    [InlineData(null, null, null)]
    public async Task Template_RejectsAmbiguousEditorValues(string? text, int? number, bool? tick)
    {
        var (client, handler) = Create(HttpMethod.Post, "/", new { id = "doc" });
        using var _ = client;

        await Assert.ThrowsAsync<ValidationException>(() => client.Documents.CreateFromTemplateAsync("t",
            [new() { RoleId = "r", Id = "s" }],
            new() { EditorFields = [new() { FieldId = "f", Value = text, NumberValue = number, CheckboxValue = tick }] }));

        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UploadHelper_ForwardsVisibilityAndImageRequirement()
    {
        var (client, handler) = Create(HttpMethod.Get, "/signers", Array.Empty<object>());
        using var _ = client;
        handler.AddJsonResponse(HttpMethod.Post, "/signers", FakeHttpMessageHandler.ApiOk(new { id = "s" }));
        handler.AddJsonResponse(HttpMethod.Post, "/v1/accounts/acc/documents", FakeHttpMessageHandler.ApiOk(new { id = "doc" }));
        handler.AddJsonResponse(HttpMethod.Post, "/v1/documents/doc/assignments", FakeHttpMessageHandler.ApiOk(new { id = "a" }));

        await client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream("%PDF-1.4"u8.ToArray()),
            FileName = "a.pdf",
            WaitForReady = false,
            Signers = [new() { FullName = "A", Email = "a@example.com" }],
            RequireSignatureImage = true,
            HideSigners = true,
            HideSignerCount = false,
        });

        handler.RequestBodies.Last().Should().Contain("\"require_signature_image\":true")
            .And.Contain("\"hide_signers\":true").And.Contain("\"hide_signer_count\":false");
    }

    [Fact]
    public async Task UpdateSigner_ClearsContactDetailsAndCancelsLinks()
    {
        var (client, handler) = Create(HttpMethod.Put, "/v1/accounts/acc/signers/s", new { id = "s" });
        using var _ = client;

        await client.Signers.UpdateAsync("s", new()
        {
            Email = "new@example.com",
            CancelPreviousLinks = true,
            ClearGovernmentId = true,
        });
        await client.Signers.UpdateAsync("s", new() { ClearEmail = true, ClearWhatsAppPhoneNumber = true });
        await Assert.ThrowsAsync<ValidationException>(() =>
            client.Signers.UpdateAsync("s", new() { CancelPreviousLinks = true, ClearWhatsAppPhoneNumber = true }));
        await Assert.ThrowsAsync<ValidationException>(() =>
            client.Signers.UpdateAsync("s", new() { Email = "new@example.com", ClearEmail = true }));

        using var body = JsonDocument.Parse(handler.RequestBodies[0]);
        handler.RequestBodies.Should().HaveCount(2);
        handler.RequestBodies[1].Should().Be("""{"email":null,"whatsapp_phone_number":null}""");
        body.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            "email", "cancel_previous_links", "government_id");
        body.RootElement.GetProperty("government_id").ValueKind.Should().Be(JsonValueKind.Null);
        body.RootElement.GetProperty("cancel_previous_links").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Tags_ListReadsEveryPageAndListPageReadsOne()
    {
        var handler = new FakeHttpMessageHandler();
        var pages = new Dictionary<string, string> { ["X-Pagination-Page-Count"] = "2", ["X-Pagination-Total-Count"] = "2" };
        handler.AddJsonResponse(HttpMethod.Get, "page=1", FakeHttpMessageHandler.ApiOk(new[] { new { id = "t1" } }), headers: pages);
        handler.AddJsonResponse(HttpMethod.Get, "page=2", FakeHttpMessageHandler.ApiOk(new[] { new { id = "t2" } }), headers: pages);
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "example", AccountId = "acc" },
            FakeHttpMessageHandler.CreateClient(handler));

        (await client.Tags.ListAsync("a")).Select(tag => tag.Id).Should().Equal("t1", "t2");
        var page = await client.Tags.ListPageAsync(new Dictionary<string, string?> { ["sort"] = "-name", ["page"] = "2" });

        page.Meta!.LastPage.Should().Be(2);
        handler.Requests.Select(request => request.RequestUri!.PathAndQuery).Should().Equal(
            "/v1/accounts/acc/tags?search=a&page=1&per-page=50",
            "/v1/accounts/acc/tags?search=a&page=2&per-page=50",
            "/v1/accounts/acc/tags?sort=-name&page=2");
    }

    [Fact]
    public async Task Tags_ListContinuesPastAFullPageWithoutPaginationHeaders()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "page=1&", FakeHttpMessageHandler.ApiOk(
            Enumerable.Range(1, 50).Select(number => new { id = $"t{number}" })));
        handler.AddJsonResponse(HttpMethod.Get, "page=2&", FakeHttpMessageHandler.ApiOk(new[] { new { id = "t51" } }));
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "example", AccountId = "acc" },
            FakeHttpMessageHandler.CreateClient(handler));

        (await client.Tags.ListAsync()).Should().HaveCount(51);
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task QueryOptions_AreForwarded()
    {
        var (client, handler) = Create(HttpMethod.Get, "/", Array.Empty<object>());
        using var _ = client;

        await client.Tags.ListExpandedForDocumentAsync("doc", "in_use");
        await client.Webhooks.ListDispatchesAsync(new() { Sort = "delivered" });
        await client.Signing.ListDocumentsAsWorkspaceAsync("s", new() { Tags = "t1,t2", Status = "certificated" });

        handler.Requests.Select(request => request.RequestUri!.PathAndQuery).Should().Equal(
            "/v1/accounts/acc/documents/doc/tags?expand=in_use",
            "/v1/accounts/acc/webhooks?sort=delivered",
            "/v1/signers/s/documents?status=certificated&tags=t1%2Ct2");
    }

    [Fact]
    public async Task ReplacementAndHandoffPreviews_AreTyped()
    {
        var preview = new { documents = new[] { new { id = "d1", name = "a.pdf" } }, channels = new[] { "Email" }, credits = 0.45 };
        var (client, handler) = Create(HttpMethod.Get, "/v1/documents/doc/signers/s/replacement", preview);
        using var _ = client;
        handler.AddJsonResponse(HttpMethod.Get, "/v1/signers/workflow", FakeHttpMessageHandler.ApiOk(new { role = "signer", handoff = preview }));

        var replacement = await client.Assignments.GetReplacementPreviewAsync("doc", "s");
        var handoff = (await client.Signing.GetWorkflowAsync("code")).GetHandoffPreview()!;

        replacement.Credits.Should().Be(0.45m);
        replacement.Documents.Should().ContainSingle().Which.Name.Should().Be("a.pdf");
        handoff.Should().BeEquivalentTo(replacement);
        handler.Requests[1].Headers.Contains("X-Api-Key").Should().BeFalse();
        new SignerWorkflow { Role = "approver" }.GetHandoffPreview().Should().BeNull();
        var malformed = new SignerWorkflow { Role = "signer", Handoff = JsonSerializer.SerializeToElement(new { credits = "x" }) };
        Assert.Throws<SerializationException>(() => malformed.GetHandoffPreview());
        Assert.Throws<SerializationException>(() => new SignerWorkflow { Role = "signer", Handoff = JsonSerializer.SerializeToElement("x") }.GetHandoffPreview());
    }

    [Fact]
    public async Task SignWithResult_ReturnsTheAssignmentUsingOnlyTheAccessCode()
    {
        var (client, handler) = Create(HttpMethod.Post, "/v1/documents/doc/assignments/a",
            new { id = "a", hide_signers = true, items = new[] { new { id = "i", field_name = "Registration" } } });
        using var _ = client;

        var assignment = await client.Signing.SignWithResultAsync("doc", "a", "code", [], scrolledToEnd: true);

        assignment.HideSigners.Should().BeTrue();
        assignment.HideSignerCount.Should().BeNull();
        assignment.Items.Should().ContainSingle().Which.FieldName.Should().Be("Registration");
        handler.Requests.Single().RequestUri!.PathAndQuery.Should().Be(
            "/v1/documents/doc/assignments/a?signer-access-code=code&scrolled_to_end=true");
        handler.Requests.Single().Headers.Contains("X-Api-Key").Should().BeFalse();
        handler.RequestBodies.Single().Should().Be("[]");
    }

    [Fact]
    public async Task PublicDocument_ReadsTheSummaryWithoutCredentials()
    {
        var (client, handler) = Create(HttpMethod.Get, "/v1/public/documents/doc",
            new { resource = "document", id = "doc", name = "Contract.pdf", page_count = "3", created_by = "Jane Doe" });
        using var _ = client;

        var document = await client.PublicDocuments.GetAsync("doc");

        document.Should().BeEquivalentTo(new PublicDocumentInfo
        {
            Resource = "document",
            Id = "doc",
            Name = "Contract.pdf",
            PageCount = "3",
            CreatedBy = "Jane Doe",
        });
        handler.Requests.Single().Headers.Contains("X-Api-Key").Should().BeFalse();
    }

    [Fact]
    public async Task BrandColorsAndEmailFailurePreference_AreSent()
    {
        var (client, handler) = Create(HttpMethod.Put, "/v1/", new { id = "acc", SignerEmailFailed = true });
        using var _ = client;

        await client.Accounts.UpdateAsync(new() { PrimaryColor = "112233", SecondaryColor = "445566" });
        var preferences = await client.Users.UpdateNotificationPreferencesAsync(new() { SignerEmailFailed = true });

        handler.RequestBodies[0].Should().Be("""{"primary_color":"112233","secondary_color":"445566"}""");
        handler.RequestBodies[1].Should().Be("""{"SignerEmailFailed":true}""");
        preferences.SignerEmailFailed.Should().BeTrue();
    }

    [Fact]
    public void CurrentSigner_ExposesRoleAndHandoff()
    {
        var details = JsonSerializer.Deserialize<DocumentDetails>(
            """{"id":"doc","current_signer":{"id":"s","role":"approver","allow_handoff":true}}""")!;

        details.CurrentSigner!.Role.Should().Be("approver");
        details.CurrentSigner.AllowHandoff.Should().BeTrue();
    }
}
