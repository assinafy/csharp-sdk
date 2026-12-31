using System.Net;
using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests;

public sealed class AssinafyClientTests
{
    [Fact]
    public void Constructor_AllowsPublicOnlyClient()
    {
        using var client = new AssinafyClient(new AssinafyClientOptions());
        client.PublicDocuments.Should().NotBeNull();
        client.Signing.Should().NotBeNull();
        client.Signatures.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_InitializesDocumentedResources()
    {
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "k", AccountId = "acc" });

        client.Accounts.Should().NotBeNull();
        client.Users.Should().NotBeNull();
        client.Documents.Should().NotBeNull();
        client.Signers.Should().NotBeNull();
        client.Assignments.Should().NotBeNull();
        client.Templates.Should().NotBeNull();
        client.Fields.Should().NotBeNull();
        client.PublicDocuments.Should().NotBeNull();
        client.Signing.Should().NotBeNull();
        client.Signatures.Should().NotBeNull();
        client.Webhooks.Should().NotBeNull();
    }

    [Fact]
    public void Create_BuildsConfiguredClient()
    {
        using var client = AssinafyClient.Create("k", "acc");
        client.Documents.Should().NotBeNull();
    }

    [Theory]
    [InlineData("", "acc")]
    [InlineData("key", " ")]
    public void Create_RequiresCredentialsAndAccount(string apiKey, string accountId)
    {
        var act = () => AssinafyClient.Create(apiKey, accountId);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void FromConfig_AcceptsSnakeCaseKeys()
    {
        using var client = AssinafyClient.FromConfig(new Dictionary<string, string?>
        {
            ["api_key"] = "k",
            ["account_id"] = "acc",
        });

        client.Documents.Should().NotBeNull();
    }

    [Fact]
    public void FromConfig_AcceptsCamelCaseKeys()
    {
        using var client = AssinafyClient.FromConfig(new Dictionary<string, string?>
        {
            ["apiKey"] = "k",
            ["accountId"] = "acc",
        });

        client.Documents.Should().NotBeNull();
    }

    [Fact]
    public async Task ApiKey_AttachesXApiKeyPerRequestWithoutMutatingClient()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/statuses",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "my-key", AccountId = "acc" }, http);

        await client.Documents.ListStatusesAsync();

        handler.Requests.Last().Headers.GetValues("X-Api-Key").Should().Contain("my-key");
        // The caller-supplied client's shared headers must not be mutated with credentials.
        http.DefaultRequestHeaders.Contains("X-Api-Key").Should().BeFalse();
    }

    [Fact]
    public async Task Token_AttachesBearerAuthorizationPerRequest()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/statuses",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { Token = "legacy", AccountId = "acc" }, http);

        await client.Documents.ListStatusesAsync();

        var auth = handler.Requests.Last().Headers.Authorization!;
        auth.Scheme.Should().Be("Bearer");
        auth.Parameter.Should().Be("legacy");
        http.DefaultRequestHeaders.Authorization.Should().BeNull();
    }

    [Fact]
    public void MutuallyExclusiveCredentials_Throw()
    {
        var act = () => new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "k", Token = "t", AccountId = "acc" });

        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public void DefaultBaseUrl_IsProductionApiV1()
    {
        using var http = new HttpClient();
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "k" }, http);

        http.BaseAddress!.ToString().Should().Be("https://api.assinafy.com.br/v1/");
    }

    [Fact]
    public void PrimaryHandler_DisablesRedirectsThatCouldForwardApiKeys()
    {
        using var handler = AssinafyClient.CreatePrimaryHandler();

        handler.AllowAutoRedirect.Should().BeFalse();
        handler.UseCookies.Should().BeFalse();
    }

    [Fact]
    public void OwnedClient_AllowsInfiniteTimeout()
    {
        using var client = new AssinafyClient(new AssinafyClientOptions
        {
            Timeout = Timeout.InfiniteTimeSpan,
        });

        client.OwnsHttpClient.Should().BeTrue();
    }

    [Theory]
    [InlineData("http://api.assinafy.com.br/v1")]
    [InlineData("https://api.assinafy.com.br/custom/v1")]
    [InlineData("https://user@example.com/v1")]
    [InlineData("https://api.assinafy.com.br/v1?target=other")]
    [InlineData("https://api.assinafy.com.br/v1#other")]
    public void BaseUrl_RejectsPlaintextAndAmbiguousDestinations(string baseUrl)
    {
        var act = () => new AssinafyClient(new AssinafyClientOptions { BaseUrl = baseUrl });

        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public void ExternalHttpClient_RequiresMatchingBaseAddress()
    {
        using var matchingHttp = new HttpClient
        {
            BaseAddress = new Uri("https://sandbox.assinafy.com.br/v1/"),
        };
        using var matchingClient = new AssinafyClient(
            new AssinafyClientOptions { BaseUrl = "https://sandbox.assinafy.com.br/v1" },
            matchingHttp);
        using var mismatchingHttp = new HttpClient
        {
            BaseAddress = new Uri("https://sandbox.assinafy.com.br/v1/"),
        };

        var mismatch = () => new AssinafyClient(new AssinafyClientOptions(), mismatchingHttp);
        mismatch.Should().Throw<ValidationException>();
    }

    [Fact]
    public async Task ExternalHttpClient_IsNotDisposedByClient()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/statuses",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        var http = FakeHttpMessageHandler.CreateClient(handler);
        var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "k", AccountId = "acc" }, http);

        client.Dispose();

        // Disposing the SDK client must not dispose a caller-supplied HttpClient: it stays usable.
        var act = async () => await client.Documents.ListStatusesAsync();
        await act.Should().NotThrowAsync();
        http.Dispose();
    }

    [Theory]
    [InlineData(SignerChannels.Email)]
    [InlineData(SignerChannels.Whatsapp)]
    [InlineData(SignerChannels.DigitalCertificate)]
    [InlineData(SignerChannels.IdDocumentFaceMatchBasic)]
    public async Task UploadAndRequestSignatures_CompletesDocumentSignerAssignmentFlow(string verificationMethod)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status = "metadata_ready" }));
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new { id = "signer-1", full_name = "Test Signer" }));
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", method = "virtual" }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);
        using var stream = new MemoryStream([1, 2, 3]);

        var result = await client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = stream,
            TeamId = "legal",
            FileName = "contract.pdf",
            WaitForReady = false,
            Reminder = ReminderCadences.Weekly,
            RequireScrollToEnd = true,
            Approvers = [new() { Id = "reviewer" }],
            AllowHandoff = false,
            Signers = [new UploadAndRequestSignaturesSigner
            {
                FullName = "Test Signer", Email = "signer@example.com", WhatsAppPhoneNumber = "+5511999990001", GovernmentId = "52998224725",
                VerificationMethod = verificationMethod,
                SignAs = "Witness",
                NotificationMethods = [verificationMethod == SignerChannels.Whatsapp ? SignerChannels.Whatsapp : SignerChannels.Email],
            }],
        });

        result.Document.Id.Should().Be("doc-1");
        result.SignerIds.Should().Equal("signer-1");
        result.Assignment.Id.Should().Be("assignment-1");
        handler.Requests.Select(request => request.Method)
            .Should().Equal(HttpMethod.Get, HttpMethod.Post, HttpMethod.Post, HttpMethod.Post);
        handler.RequestBodies[2].Should().Contain("team_id").And.Contain("legal");
        using var signerBody = JsonDocument.Parse(handler.RequestBodies[1]);
        signerBody.RootElement.GetProperty("government_id").GetString().Should().Be("52998224725");
        using var assignmentBody = JsonDocument.Parse(handler.RequestBodies[3]);
        assignmentBody.RootElement.GetProperty("signers")[0].GetProperty("verification_method").GetString()
            .Should().Be(verificationMethod);
        assignmentBody.RootElement.GetProperty("signers")[0].GetProperty("sign_as").GetString()
            .Should().Be("Witness");
        assignmentBody.RootElement.GetProperty("require_scroll_to_end").GetBoolean().Should().BeTrue();
        assignmentBody.RootElement.GetProperty("allow_handoff").GetBoolean().Should().BeFalse();
        assignmentBody.RootElement.GetProperty("approvers")[0].GetProperty("id").GetString().Should().Be("reviewer");
        assignmentBody.RootElement.GetProperty("reminder").GetString().Should().Be("weekly");
    }

    [Fact]
    public async Task UploadAndRequestSignatures_ReturnsTheReadyDocumentWithPages()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status = "uploaded" }));
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(new
            {
                id = "doc-1",
                status = "metadata_ready",
                pages = new[] { new { id = "page-1", number = 1 } },
            }));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new { id = "signer-1" }));
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1" }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(new AssinafyClientOptions { AccountId = "acc" }, http);
        using var stream = new MemoryStream([1]);

        var result = await client.UploadAndRequestSignaturesAsync(new()
        {
            FileStream = stream,
            FileName = "contract.pdf",
            Signers = [new() { FullName = "Signer", WhatsAppPhoneNumber = "+5511999990001", VerificationMethod = SignerChannels.Whatsapp }],
        });

        result.Document.Status.Should().Be("metadata_ready");
        result.Document.Pages.Should().ContainSingle().Which.Id.Should().Be("page-1");
        handler.Requests.Select(request => request.Method)
            .Should().Equal(HttpMethod.Post, HttpMethod.Post, HttpMethod.Get, HttpMethod.Post);
    }

    [Fact]
    public async Task UploadAndRequestSignatures_BuildsCollectEntriesFromCreatedSignerIds()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status = "metadata_ready" }));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new { id = "signer-1", full_name = "Test Signer" }));
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", method = "collect" }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);
        IReadOnlyList<string>? receivedSignerIds = null;

        var result = await client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1, 2, 3]),
            FileName = "contract.pdf",
            WaitForReady = false,
            Method = AssignmentMethods.Collect,
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Test Signer", WhatsAppPhoneNumber = "+5511999990001", VerificationMethod = SignerChannels.Whatsapp }],
            EntriesFactory = signerIds =>
            {
                receivedSignerIds = signerIds;
                return
                [
                    new AssignmentEntry
                    {
                        PageId = "page-1",
                        Fields =
                        [
                            new AssignmentEntryField
                            {
                                SignerId = signerIds[0],
                                FieldId = "field-1",
                                DisplaySettings = new() { Left = 1, Top = 1, Width = 60, Height = 20, FontSize = 12 },
                            },
                        ],
                    },
                ];
            },
        });

        receivedSignerIds.Should().Equal("signer-1");
        result.SignerIds.Should().Equal("signer-1");
        using var body = JsonDocument.Parse(handler.RequestBodies[^1]);
        var entry = body.RootElement.GetProperty("entries").EnumerateArray().Single();
        var field = entry.GetProperty("fields").EnumerateArray().Single();
        field.GetProperty("signer_id").GetString().Should().Be("signer-1");
    }

    [Fact]
    public async Task UploadAndRequestSignatures_RejectsMissingOrAmbiguousCollectEntriesBeforeUploading()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);

        var missing = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Method = AssignmentMethods.Collect,
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Test Signer" }],
        });
        var ambiguous = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Method = AssignmentMethods.Collect,
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Test Signer" }],
            Entries = [],
            EntriesFactory = _ => [],
        });

        await missing.Should().ThrowAsync<ValidationException>();
        await ambiguous.Should().ThrowAsync<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UploadAndRequestSignatures_RejectsCollectCertificateBeforeUploading()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Method = AssignmentMethods.Collect,
            Signers = [new UploadAndRequestSignaturesSigner
            {
                FullName = "Test Signer",
                VerificationMethod = SignerChannels.DigitalCertificate,
            }],
            Entries = [new AssignmentEntry
            {
                PageId = "page",
                Fields = [new AssignmentEntryField { SignerId = "signer", FieldId = "field" }],
            }],
        });

        var exception = (await act.Should().ThrowAsync<ValidationException>()).Which;
        exception.Code.Should().Be("digital_certificate_requires_virtual");
        handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadAndRequestSignatures_RejectsInvalidFactoryResultBeforeUpload(bool empty)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new { id = "signer-1", full_name = "Test Signer" }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            WaitForReady = false,
            Method = AssignmentMethods.Collect,
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Test Signer", WhatsAppPhoneNumber = "+5511999990001", VerificationMethod = SignerChannels.Whatsapp }],
            EntriesFactory = _ => empty ? [] : [new AssignmentEntry
            {
                PageId = "page",
                Fields = [new() { FieldId = "field", SignerId = "signer-1" }],
            }],
        });

        await act.Should().ThrowAsync<ValidationException>();
        handler.Requests.Single().RequestUri!.AbsolutePath.Should().Be("/v1/accounts/acc/signers");
    }

    [Fact]
    public async Task UploadAndRequestSignatures_TreatsTwoCapacitiesAsOneCertificateSigner()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new[] { new { id = "s", email = "owner@example.com", full_name = "Owner" } }));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents", FakeHttpMessageHandler.ApiOk(new { id = "d" }));
        handler.AddJsonResponse(HttpMethod.Post, "/documents/d/assignments", FakeHttpMessageHandler.ApiOk(new { id = "a" }));
        using var client = Client(handler);
        UploadAndRequestSignaturesSigner Role(string capacity) => new()
        {
            FullName = "Owner",
            Email = "owner@example.com",
            SignAs = capacity,
            VerificationMethod = SignerChannels.DigitalCertificate,
        };
        var result = await client.UploadAndRequestSignaturesAsync(new()
        {
            FileStream = new MemoryStream([1]),
            FileName = "agreement.pdf",
            WaitForReady = false,
            Signers = [Role("Party"), Role("Witness")],
        });
        result.SignerIds.Should().Equal("s", "s");
        using var body = JsonDocument.Parse(handler.RequestBodies.Last());
        body.RootElement.GetProperty("signers").EnumerateArray().Select(s => s.GetProperty("sign_as").GetString())
            .Should().Equal("Party", "Witness");
    }

    [Fact]
    public async Task UploadAndRequestSignatures_RejectsInvalidStepsAndRepeatedContactsBeforeUpload()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new[] { new { id = "s", email = "owner@example.com", full_name = "Owner" } }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);
        var signer = new UploadAndRequestSignaturesSigner { FullName = "Owner", Email = "owner@example.com", Step = 2 };
        var options = new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "document.pdf",
            Signers = [signer, signer],
        };
        await Assert.ThrowsAsync<ValidationException>(() => client.UploadAndRequestSignaturesAsync(options));
        handler.Requests.Should().BeEmpty();
        signer.Step = 1;
        await Assert.ThrowsAsync<ValidationException>(() => client.UploadAndRequestSignaturesAsync(options));
        handler.Requests.Should().HaveCount(2).And.OnlyContain(r => r.Method == HttpMethod.Get);
    }

    [Fact]
    public async Task UploadAndRequestSignatures_ValidatesAllSignersBeforeUploading()
    {
        var handler = new FakeHttpMessageHandler();
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        using var client = new AssinafyClient(
            new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" }, http);

        await ((Func<Task>)(() => client.UploadAndRequestSignaturesAsync(
            new UploadAndRequestSignaturesOptions
            {
                FileStream = new MemoryStream([1]),
                FileName = "contract.pdf",
                Signers = [new UploadAndRequestSignaturesSigner { FullName = "" }],
            }))).Should().ThrowAsync<ValidationException>();

        handler.Requests.Should().BeEmpty();
    }

    private static AssinafyClient Client(FakeHttpMessageHandler handler) =>
        new(new AssinafyClientOptions { ApiKey = "key", AccountId = "acc" },
            FakeHttpMessageHandler.CreateClient(handler));

    [Theory]
    [InlineData("https://user:pw@api.assinafy.com.br/v1/")]
    [InlineData("https://api.assinafy.com.br/v1/#fragment")]
    [InlineData("https://api.assinafy.com.br/v1")]
    public void SuppliedHttpClient_RejectsBaseAddressThatIsNotExactlyTheBaseUrl(string baseAddress)
    {
        using var http = new HttpClient(new FakeHttpMessageHandler()) { BaseAddress = new Uri(baseAddress) };

        var act = () => new AssinafyClient(new AssinafyClientOptions(), http);

        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public async Task SuppliedHttpClient_AlreadyUsedWithoutBaseAddress_IsAValidationError()
    {
        using var http = new HttpClient(new FakeHttpMessageHandler());
        using var _ = await http.GetAsync("https://api.assinafy.com.br/v1/documents/doc-1");

        var act = () => new AssinafyClient(new AssinafyClientOptions(), http);

        act.Should().Throw<ValidationException>().WithMessage("*BaseAddress*");
    }

    [Fact]
    public async Task Requests_SendTheSdkUserAgentAndJsonAccept()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/documents/doc-1",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1" }));
        using var client = Client(handler);

        await client.Documents.GetAsync("doc-1");

        var version = typeof(AssinafyClient).Assembly.GetName().Version!.ToString(3);
        var request = handler.Requests.Single();
        request.Headers.UserAgent.ToString().Should().Be($"assinafy-csharp-sdk/{version}");
        request.Headers.Accept.ToString().Should().Be("application/json");
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData(" key", null)]
    [InlineData("key ", null)]
    [InlineData("k y", null)]
    [InlineData("ké", null)]
    [InlineData(null, "   ")]
    [InlineData(null, " token")]
    public void Credentials_RejectWhitespaceAndNonAsciiWithoutEchoingTheValue(string? apiKey, string? token)
    {
        var act = () => new AssinafyClient(new AssinafyClientOptions { ApiKey = apiKey, Token = token });

        var message = act.Should().Throw<ValidationException>().Which.Message;
        message.Should().NotContain((apiKey ?? token)!);
    }

    [Fact]
    public void FromConfig_RejectsApiKeyTogetherWithToken()
    {
        var act = () => AssinafyClient.FromConfig(new Dictionary<string, string?>
        {
            ["api_key"] = "k",
            ["token"] = "t",
            ["account_id"] = "acc",
        });

        act.Should().Throw<ValidationException>().WithMessage("*mutually exclusive*");
    }

    [Fact]
    public async Task UploadAndRequestSignatures_RejectsAnInvalidFileBeforeAnySignerRequest()
    {
        var handler = new FakeHttpMessageHandler();
        using var client = Client(handler);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.exe",
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Ana", Email = "ana@example.com" }],
        });

        await act.Should().ThrowAsync<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UploadAndRequestSignatures_TreatsAStoredContactWithoutANameAsAMismatch()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers?search=ana%40example.com",
            FakeHttpMessageHandler.ApiOk(new[] { new { id = "signer-existing", full_name = (string?)null, email = "ana@example.com" } }));
        using var client = Client(handler);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Ana", Email = "ana@example.com" }],
        });

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadAndRequestSignatures_ReusesAnExistingContactByEmailBeforeUploading(bool exists)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers?search=ana%40example.com",
            FakeHttpMessageHandler.ApiOk(exists
                ? [new { id = "signer-existing", full_name = "ana", email = "ANA@example.com", whatsapp_phone_number = "+5511999998888", government_id = "123.456.789-09" }]
                : Array.Empty<object>()));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            FakeHttpMessageHandler.ApiOk(new { id = "signer-new", email = "ana@example.com" }));
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/documents",
            FakeHttpMessageHandler.ApiOk(new { id = "doc-1", status = "metadata_ready" }));
        handler.AddJsonResponse(HttpMethod.Post, "/documents/doc-1/assignments",
            FakeHttpMessageHandler.ApiOk(new { id = "assignment-1", method = "virtual" }));
        using var client = Client(handler);

        var result = await client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1, 2, 3]),
            FileName = "contract.pdf",
            WaitForReady = false,
            Signers = [new UploadAndRequestSignaturesSigner
            {
                FullName = "Ana", Email = "ana@example.com", WhatsAppPhoneNumber = "(11) 99999-8888", GovernmentId = "12345678909",
            }],
        });

        result.SignerIds.Should().Equal(exists ? "signer-existing" : "signer-new");
        string[] expected = exists
            ? ["GET /v1/accounts/acc/signers", "POST /v1/accounts/acc/documents", "POST /v1/documents/doc-1/assignments"]
            : ["GET /v1/accounts/acc/signers", "POST /v1/accounts/acc/signers", "POST /v1/accounts/acc/documents", "POST /v1/documents/doc-1/assignments"];
        handler.Requests.Select(request => $"{request.Method} {request.RequestUri!.AbsolutePath}")
            .Should().Equal(expected);
        using var assignment = JsonDocument.Parse(handler.RequestBodies[^1]);
        assignment.RootElement.GetProperty("signers")[0].GetProperty("id").GetString()
            .Should().Be(result.SignerIds[0]);
    }

    [Fact]
    public async Task UploadAndRequestSignatures_SignerFailureLeavesNoDocument()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/signers",
            new { status = 400, message = "Invalid signer" }, HttpStatusCode.BadRequest);
        using var client = Client(handler);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Signers = [new UploadAndRequestSignaturesSigner { FullName = "Ana", WhatsAppPhoneNumber = "+5511999990001", VerificationMethod = SignerChannels.Whatsapp }],
        });

        await act.Should().ThrowAsync<ApiException>();
        handler.Requests.Should().ContainSingle();
    }

    [Theory]
    [InlineData("Ana Souza", null, null)]
    [InlineData("Ana", "+5521999998888", null)]
    [InlineData("Ana", "8888", null)]
    [InlineData("Ana", "999998888", null)]
    [InlineData("Ana", null, "98765432100")]
    public async Task UploadAndRequestSignatures_RejectsAnExistingContactWithDifferentIdentity(
        string fullName, string? phone, string? governmentId)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/accounts/acc/signers?search=ana%40example.com",
            FakeHttpMessageHandler.ApiOk(new[]
            {
                new { id = "signer-existing", full_name = "Ana", email = "ana@example.com", whatsapp_phone_number = "+5511999998888", government_id = "12345678909" },
            }));
        using var client = Client(handler);

        var act = () => client.UploadAndRequestSignaturesAsync(new UploadAndRequestSignaturesOptions
        {
            FileStream = new MemoryStream([1]),
            FileName = "contract.pdf",
            Signers = [new UploadAndRequestSignaturesSigner { FullName = fullName, Email = "ana@example.com", WhatsAppPhoneNumber = phone, GovernmentId = governmentId }],
        });

        await act.Should().ThrowAsync<ValidationException>().WithMessage("*already exists with a different*");
        handler.Requests.Should().ContainSingle().Which.Method.Should().Be(HttpMethod.Get);
    }
}
