using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class AssignmentResourceTests
{
    private static AssignmentResource CreateResource(
        FakeHttpMessageHandler handler,
        string? defaultAccountId = null)
        => new(FakeHttpMessageHandler.CreateClient(handler), defaultAccountId);

    [Fact]
    public async Task Collect_CanInferFieldOwnersOnlyOnImmediateCreation()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/documents/doc/assignments";
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(new { id = "a" }));
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "example" }, FakeHttpMessageHandler.CreateClient(handler));
        var request = new CreateAssignmentRequest
        {
            Method = AssignmentMethods.Collect,
            ExpiresAtUnixSeconds = 2100000000,
            Entries = [new()
            {
                PageId = "page",
                Fields = [new()
                {
                    FieldId = "field", SignerId = "owner",
                    DisplaySettings = new() { Left = 1, Top = 1, Width = 60, Height = 20, FontSize = 12 },
                }],
            }],
        };
        await client.Assignments.CreateAsync("doc", request);
        await Assert.ThrowsAsync<ValidationException>(() => client.ScheduledSends.ScheduleAssignmentAsync("doc", request, DateTimeOffset.UtcNow.AddDays(1)));
        request.Signers = ["other"];
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", request));
        request.Signers = ["owner"];
        request.Entries[0].Fields[0].DisplaySettings = null;
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", request));
        request.Entries = [];
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", request));
        handler.Requests.Single().RequestUri!.PathAndQuery.Should().Be(path);
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.TryGetProperty("signers", out _).Should().BeFalse();
        body.RootElement.GetProperty("entries")[0].GetProperty("fields")[0].GetProperty("signer_id").GetString().Should().Be("owner");
        body.RootElement.GetProperty("expires_at").GetInt64().Should().Be(2100000000);
    }

    [Fact]
    public void Create_RejectsAmbiguousSignersAndExpirations()
    {
        Assert.Throws<ValidationException>(() => AssignmentResource.BuildPayload(new() { SignerIds = ["abc", "ABC "] }));
        Assert.Throws<ValidationException>(() => AssignmentResource.BuildPayload(new() { Signers = [new() { Id = "a", Step = 0 }] }));
        Assert.Throws<ValidationException>(() => AssignmentResource.BuildPayload(new()
        {
            Signers = ["a"],
            ExpiresAt = "2028-01-01",
            ExpiresAtUnixSeconds = 0,
        }));
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData(1, 3)]
    [InlineData(1, 1)]
    [InlineData(null, null)]
    public void CertificateSigner_RequiresItsOwnContiguousStep(int? first, int? second)
    {
        var request = new CreateAssignmentRequest
        {
            Signers = [new() { Id = "a", Step = first, VerificationMethod = SignerChannels.DigitalCertificate },
                new() { Id = "b", Step = second }],
        };
        Assert.Throws<ValidationException>(() => AssignmentResource.BuildPayload(request));
    }

    [Theory]
    [InlineData("Unknown", "Email", false)]
    [InlineData("Email", "Whatsapp", false)]
    [InlineData("Whatsapp", "Email", false)]
    [InlineData("DigitalCertificate", "Email", true)]
    [InlineData("IdDocumentFaceMatchBasic", "Whatsapp", true)]
    [InlineData("Email", "Email", false, "Whatsapp")]
    public async Task IncompatibleMethods_AreRejectedBeforeSending(string verification, string channel, bool embedded, string? extra = null)
    {
        var handler = new FakeHttpMessageHandler();
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "example", AccountId = "a" }, FakeHttpMessageHandler.CreateClient(handler));
        string[] channels = extra is null ? [channel] : [channel, extra];
        var request = new CreateAssignmentRequest
        {
            Signers = [new() { Id = "s", VerificationMethod = verification, Embedded = embedded, NotificationMethods = channels }],
        };
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.CreateAsync("doc", request));
        await Assert.ThrowsAsync<ValidationException>(() => client.Assignments.EstimateCostAsync("doc", request));
        await Assert.ThrowsAsync<ValidationException>(() => client.Documents.CreateFromTemplateAsync("template",
            [new() { Id = "s", RoleId = "r", VerificationMethod = verification, Embedded = embedded, NotificationMethods = channels }]));
        await Assert.ThrowsAsync<ValidationException>(() => client.Envelopes.CreateAsync(new()
        {
            Name = "Envelope",
            Documents = [new() { Id = "d", SignerIds = ["s"] }],
            Signers = [new() { Id = "s", VerificationMethod = verification, Embedded = embedded, NotificationMethods = channels }],
        }));
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public void BuildPayload_NormalisesStringSignerIds()
    {
        var body = AssignmentResource.BuildPayload(new CreateAssignmentRequest
        {
            Signers = ["a", "b"],
        });

        body["method"].Should().Be("virtual");
        var signers = JsonSerializer.SerializeToElement(body["signers"], BaseResource.JsonOptions);
        signers.GetArrayLength().Should().Be(2);
        signers[0].GetProperty("id").GetString().Should().Be("a");
        signers[1].GetProperty("id").GetString().Should().Be("b");
    }

    [Fact]
    public void BuildPayload_AcceptsLegacySignerIds()
    {
        var body = AssignmentResource.BuildPayload(new CreateAssignmentRequest
        {
            SignerIds = ["a"],
        });

        var signers = JsonSerializer.SerializeToElement(body["signers"], BaseResource.JsonOptions);
        signers[0].GetProperty("id").GetString().Should().Be("a");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssignmentPayload_PreservesExplicitEmptyNotificationMethods(bool estimate)
    {
        var request = new CreateAssignmentRequest
        {
            Signers = [new SignerRef { Id = "signer", NotificationMethods = [] }],
        };

        var payload = estimate ? AssignmentResource.BuildEstimatePayload(request) : AssignmentResource.BuildPayload(request);

        var signer = JsonSerializer.SerializeToElement(payload, BaseResource.JsonOptions).GetProperty("signers")[0];
        signer.GetProperty("notification_methods").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public void BuildEstimatePayload_UsesOnlyDocumentedFields()
    {
        var body = AssignmentResource.BuildEstimatePayload(new CreateAssignmentRequest
        {
            Signers =
            [
                new SignerRef { Id = "a", VerificationMethod = "Whatsapp", Step = 1, Embedded = false },
                new SignerRef(),
            ],
            Message = "ignored",
        });

        var signers = JsonSerializer.SerializeToElement(body["signers"], BaseResource.JsonOptions);
        signers[0].GetProperty("verification_method").GetString().Should().Be("Whatsapp");
        signers[0].GetProperty("id").GetString().Should().Be("a");
        signers[0].GetProperty("step").GetInt32().Should().Be(1);
        signers[0].GetProperty("embedded").GetBoolean().Should().Be(false);
        signers[1].EnumerateObject().Should().BeEmpty();
        body.Should().NotContainKey("message");
        signers.GetArrayLength().Should().Be(2);
    }

    [Fact]
    public void BuildEstimatePayload_SendsSignersAlongsideCollectEntries()
    {
        var body = AssignmentResource.BuildEstimatePayload(new CreateAssignmentRequest
        {
            Method = "collect",
            Signers = [new SignerRef { VerificationMethod = "Email" }],
            Entries = [new AssignmentEntry
            {
                PageId = "p1",
                Fields = [new AssignmentEntryField { SignerId = "s1", FieldId = "f1" }],
            }],
        });

        // collect is priced per signer too, so the channels must reach the API.
        var signers = JsonSerializer.SerializeToElement(body["signers"], BaseResource.JsonOptions);
        signers[0].GetProperty("verification_method").GetString().Should().Be("Email");
        body.Should().ContainKey("entries");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DigitalCertificate_RequiresVirtualAssignmentBeforeTransport(bool estimate)
    {
        var handler = new FakeHttpMessageHandler();
        var resource = CreateResource(handler);
        var request = new CreateAssignmentRequest
        {
            Method = AssignmentMethods.Collect,
            Signers = [new SignerRef { Id = "signer", VerificationMethod = SignerChannels.DigitalCertificate }],
            Entries = [new AssignmentEntry
            {
                PageId = "page",
                Fields = [new AssignmentEntryField { SignerId = "signer", FieldId = "field" }],
            }],
        };

        Func<Task> act = estimate
            ? () => resource.EstimateCostAsync("document", request)
            : () => resource.CreateAsync("document", request);

        var exception = (await act.Should().ThrowAsync<ValidationException>()).Which;
        exception.Code.Should().Be("digital_certificate_requires_virtual");
        handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("virtual")]
    [InlineData("collect")]
    public void BuildEstimatePayload_RequiresAtLeastOneSigner(string method)
    {
        // The API refuses a signer-less estimate in either mode.
        var act = () => AssignmentResource.BuildEstimatePayload(new CreateAssignmentRequest
        {
            Method = method,
            Entries = [new AssignmentEntry
            {
                PageId = "p1",
                Fields = [new AssignmentEntryField { SignerId = "s1", FieldId = "f1" }],
            }],
        });

        act.Should().Throw<ValidationException>().WithMessage("*At least one signer*");
    }

    [Fact]
    public void BuildPayload_IncludesOptionalFieldsWhenProvided()
    {
        var body = AssignmentResource.BuildPayload(new CreateAssignmentRequest
        {
            Signers = ["a"],
            Message = "hi",
            ExpiresAt = "2026-12-31T00:00:00Z",
            Reminder = ReminderCadences.Weekly,
            CopyReceivers = ["c"],
        });

        body["message"].Should().Be("hi");
        body["expires_at"].Should().Be("2026-12-31T00:00:00Z");
        body["reminder"].Should().Be("weekly");
        body["copy_receiver_ids"].Should().BeEquivalentTo(new[] { "c" });
        body.Should().NotContainKey("copy_receivers");
    }

    [Fact]
    public void BuildPayload_ThrowsOnEmptySigners()
    {
        var act = () => AssignmentResource.BuildPayload(new CreateAssignmentRequest { Signers = [] });
        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public async Task Create_PostsToCorrectUrlWithNormalisedBody()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", method = "virtual" }));

        var resource = CreateResource(handler);
        var result = await resource.CreateAsync("doc-1", new CreateAssignmentRequest
        {
            Signers = ["s1", "s2"],
        });

        result.Id.Should().Be("assignment-1");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/documents/doc-1/assignments");
        using var postBody = JsonDocument.Parse(handler.RequestBodies.Single());
        postBody.RootElement.GetRawText().Should().Be("""{"method":"virtual","signers":[{"id":"s1"},{"id":"s2"}]}""");
    }

    [Fact]
    public void SignerCapacities_MatchTheApiEnum()
    {
        typeof(SignerCapacities).GetFields().Select(field => (string)field.GetRawConstantValue()!).Should().Equal(
            "Sign", "Approve", "Acknowledge", "Party", "Witness", "Intervening", "Receipt",
            "IssuerEndorserGuarantor", "IssuerEndorserGuarantorSurety", "Surety", "PartySurety", "JointDebtor",
            "PartyJointDebtor", "ContractingParty", "ContractedParty", "Landlord", "Tenant", "Buyer", "Seller",
            "AttorneyInFact", "LegalRepresentative", "Employer", "Employee");
        typeof(SignerCapacities).GetFields().Should().OnlyContain(field => field.Name == (string)field.GetRawConstantValue()!);
    }

    [Fact]
    public void ReminderCadences_MatchTheApiEnum()
    {
        typeof(ReminderCadences).GetFields().Select(field => (string)field.GetRawConstantValue()!)
            .Should().Equal("daily", "weekly");
    }

    [Fact]
    public async Task Create_SerializesDocumentedCollectDisplaySettings()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", method = "collect" }));

        await CreateResource(handler).CreateAsync("doc-1", new CreateAssignmentRequest
        {
            Method = "collect",
            Signers = ["s1"],
            Entries =
            [
                new AssignmentEntry
                {
                    PageId = "page-1",
                    Fields =
                    [
                        new AssignmentEntryField
                        {
                            SignerId = "s1",
                            FieldId = "field-1",
                            DisplaySettings = new DisplaySettings
                            {
                                Left = 69,
                                Top = 282,
                                Width = 421,
                                Height = 45.86,
                                FontSize = 22,
                                FontFamily = "Arial",
                                BackgroundColor = "#D5EBFF",
                            },
                        },
                    ],
                },
            ],
        });

        var settings = JsonDocument.Parse(handler.RequestBodies.Last(b => b.Length > 0))
            .RootElement.GetProperty("entries")[0].GetProperty("fields")[0]
            .GetProperty("display_settings");
        settings.GetProperty("left").GetDouble().Should().Be(69);
        settings.GetProperty("top").GetDouble().Should().Be(282);
        settings.GetProperty("fontSize").GetDouble().Should().Be(22);
        settings.GetProperty("fontFamily").GetString().Should().Be("Arial");
        settings.GetProperty("backgroundColor").GetString().Should().Be("#D5EBFF");
        settings.TryGetProperty("x", out _).Should().BeFalse();
        settings.TryGetProperty("y", out _).Should().BeFalse();
    }

    [Fact]
    public void BuildPayload_RejectsInvalidCollectGeometry()
    {
        var act = () => AssignmentResource.BuildPayload(new CreateAssignmentRequest
        {
            Method = "collect",
            Signers = ["s1"],
            Entries =
            [
                new AssignmentEntry
                {
                    PageId = "page-1",
                    Fields =
                    [
                        new AssignmentEntryField
                        {
                            SignerId = "s1",
                            FieldId = "field-1",
                            DisplaySettings = new DisplaySettings
                            {
                                Left = 0,
                                Top = 0,
                                Width = 0,
                                Height = 10,
                                FontSize = 12,
                            },
                        },
                    ],
                },
            ],
        });

        act.Should().Throw<ValidationException>().WithMessage("*positive width*");
    }

    [Fact]
    public async Task List_ExplicitAccountOverridesConfiguredAccount()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/assignments",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        await CreateResource(handler, "configured-account").ListAsync(accountId: "legacy-account");

        handler.Requests.Single().RequestUri!.Query.Should().Contain("accountId=legacy-account");
    }

    [Fact]
    public async Task EstimateCost_AcceptsSignerDescriptorsWithoutIds()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/estimate-cost",
            FakeHttpMessageHandler.ApiOk(new { documents = 1, total_credits = 0.45m, has_sufficient_resources = true }));

        var resource = CreateResource(handler);
        var result = await resource.EstimateCostAsync("doc-1", new CreateAssignmentRequest
        {
            Signers = [new SignerRef { VerificationMethod = "Whatsapp" }],
        });

        result.TotalCredits.Should().Be(0.45m);
        var postBody = JsonDocument.Parse(handler.RequestBodies.Last(b => b.Length > 0));
        var signers = postBody.RootElement.GetProperty("signers").EnumerateArray().ToList();
        signers[0].GetProperty("verification_method").GetString().Should().Be("Whatsapp");
        signers[0].TryGetProperty("id", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ResetExpiration_SerializesNullExpiration()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/reset-expiration",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", expires_at = (string?)null }));

        var resource = CreateResource(handler);
        await resource.ResetExpirationAsync("doc-1", "assignment-1", null);

        var body = JsonDocument.Parse(handler.RequestBodies.Last(b => b.Length > 0));
        body.RootElement.GetProperty("expires_at").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("a", null, false)]
    [InlineData("a", "Witness", false)]
    [InlineData("a", "Sign", true)]
    [InlineData("A", "Sign", false)]
    [InlineData("a ", "Sign", false)]
    public void RepeatedContact_RequiresExactIdDistinctCapacitiesAndMatchingSettings(string id, string? role, bool embedded)
    {
        Assert.Throws<ValidationException>(() => AssignmentResource.BuildPayload(new()
        {
            Signers = [new() { Id = "a", SignAs = "Witness" }, new() { Id = id, SignAs = role, Embedded = embedded }],
        }));
    }

    [Fact]
    public async Task Collect_EachCapacityOwnsFields()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/documents/doc/assignments";
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(new { id = "a" }));
        var resource = CreateResource(handler);
        AssignmentEntryField Field(string capacity) => new()
        {
            SignerId = "s",
            SignAs = capacity,
            FieldId = "f",
            DisplaySettings = new() { Left = 1, Top = 1, Width = 100, Height = 20, FontSize = 12 },
        };
        var fields = new[] { Field("Sign"), Field("Witness") };
        var request = new CreateAssignmentRequest
        {
            Method = AssignmentMethods.Collect,
            Signers = [new() { Id = "s", SignAs = "Sign" }, new() { Id = "s", SignAs = "Witness", VerificationMethod = "Email" }],
            Entries = [new() { PageId = "p", Fields = fields }],
        };
        await resource.CreateAsync("doc", request);
        fields[1].SignAs = "Party";
        await Assert.ThrowsAsync<ValidationException>(() => resource.CreateAsync("doc", request));
        fields[1].SignAs = "Sign";
        await Assert.ThrowsAsync<ValidationException>(() => resource.CreateAsync("doc", request));
        handler.Requests.Single().RequestUri!.PathAndQuery.Should().Be(path);
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.GetProperty("entries")[0].GetProperty("fields").EnumerateArray()
            .Select(f => f.GetProperty("sign_as").GetString()).Should().Equal("Sign", "Witness");
    }
}
