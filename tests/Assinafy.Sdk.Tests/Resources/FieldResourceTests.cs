using System.Text.Json;
using Assinafy.Sdk.Exceptions;
using Assinafy.Sdk.Models;
using Assinafy.Sdk.Resources;
using Assinafy.Sdk.Tests.Helpers;
using FluentAssertions;
using Xunit;

namespace Assinafy.Sdk.Tests.Resources;

public sealed class FieldResourceTests
{
    private static FieldResource CreateResource(FakeHttpMessageHandler handler, string? accountId = "acc")
        => new(FakeHttpMessageHandler.CreateClient(handler), accountId);

    [Fact]
    public async Task Create_PostsToAccountFields()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/accounts/acc/fields",
            FakeHttpMessageHandler.ApiOk(new { id = "field-1", name = "CPF", type = "cpf", is_active = true }));

        var resource = CreateResource(handler);
        var result = await resource.CreateAsync(new CreateFieldDefinitionRequest
        {
            Name = "CPF",
            Type = "cpf",
            Regex = "^[0-9]+$",
            IsRequired = true,
            IsActive = false,
        });

        result.Id.Should().Be("field-1");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/accounts/acc/fields");
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo("name", "type", "regex", "is_required", "is_active");
        body.RootElement.GetProperty("name").GetString().Should().Be("CPF");
        body.RootElement.GetProperty("type").GetString().Should().Be("cpf");
        body.RootElement.GetProperty("regex").GetString().Should().Be("^[0-9]+$");
        body.RootElement.GetProperty("is_required").GetBoolean().Should().BeTrue();
        body.RootElement.GetProperty("is_active").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Choice_UsesExactOptionsAndOnlyUpdatesSuppliedSettings()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/accounts/acc/fields";
        var choice = new { id = "f", type = "choice", choices = new[] { "Monthly", "Annual" }, display = "radio" };
        handler.AddJsonResponse(HttpMethod.Post, path, FakeHttpMessageHandler.ApiOk(choice));
        handler.AddJsonResponse(HttpMethod.Put, path + "/f", FakeHttpMessageHandler.ApiOk(choice));
        var resource = CreateResource(handler);

        var field = await resource.CreateAsync(new() { Name = "Plan", Type = "choice", Choices = choice.choices, Display = "radio" });
        field.Choices.Should().Equal(choice.choices);
        field.Display.Should().Be("radio");
        await resource.UpdateAsync(field.Id, new() { Choices = ["A", "B"], Display = "menu", IsRequired = false });

        handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(path, path + "/f");
        using var create = JsonDocument.Parse(handler.RequestBodies[0]);
        create.RootElement.GetProperty("choices")[1].GetString().Should().Be("Annual");
        create.RootElement.GetProperty("display").GetString().Should().Be("radio");
        handler.RequestBodies[1].Should().Be("""{"is_required":false,"choices":["A","B"],"display":"menu"}""");
    }

    [Fact]
    public async Task Validation_PreservesRequiredNullKeysAndBooleanValues()
    {
        var handler = new FakeHttpMessageHandler();
        const string path = "/v1/accounts/acc/fields";
        handler.AddJsonResponse(HttpMethod.Post, path + "/f/validate", FakeHttpMessageHandler.ApiOk(new { success = true }));
        handler.AddJsonResponse(HttpMethod.Post, path + "/validate-multiple", FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));
        var resource = CreateResource(handler);

        await resource.ValidateAsWorkspaceAsync("f", new() { Value = null });
        await resource.ValidateMultipleAsync([new() { FieldId = "f", Value = null }, new() { FieldId = "g", Value = false }], "code");

        handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Should().Equal(path + "/f/validate", path + "/validate-multiple?signer-access-code=code");
        handler.RequestBodies.Should().Equal("""{"value":null}""", """[{"field_id":"f","value":null},{"field_id":"g","value":false}]""");
    }

    [Fact]
    public async Task List_AddsIncludeFlags()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "include_standard=true",
            FakeHttpMessageHandler.ApiOk(Array.Empty<object>()));

        var resource = CreateResource(handler);
        await resource.ListAsync(new FieldListParams { IncludeStandard = true, IncludeInactive = false });

        handler.Requests.Should().Contain(r =>
            r.RequestUri!.Query.Contains("include_standard=true") && r.RequestUri.Query.Contains("include_inactive=false"));
    }

    [Fact]
    public async Task Update_SendsTypeRequiredStateAndExplicitClears()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Put, "/accounts/acc/fields/field-1",
            FakeHttpMessageHandler.ApiOk(new { id = "field-1", name = "Reference", type = "text" }));
        var resource = CreateResource(handler);

        await resource.UpdateAsync("field-1", new UpdateFieldDefinitionRequest
        {
            Name = "Reference",
            ClearRegex = true,
            IsActive = false,
            Type = "text",
            IsRequired = true,
        });

        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Put);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/accounts/acc/fields/field-1");
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        body.RootElement.EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo("name", "regex", "is_active", "type", "is_required");
        body.RootElement.GetProperty("name").GetString().Should().Be("Reference");
        body.RootElement.GetProperty("regex").ValueKind.Should().Be(JsonValueKind.Null);
        body.RootElement.GetProperty("is_active").GetBoolean().Should().BeFalse();

        body.RootElement.GetProperty("type").GetString().Should().Be("text");
        body.RootElement.GetProperty("is_required").GetBoolean().Should().BeTrue();

        var invalid = () => resource.UpdateAsync("field-1", new UpdateFieldDefinitionRequest
        {
            Regex = ".+",
            ClearRegex = true,
        });
        await invalid.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Validate_AddsSignerAccessCodeWhenProvided()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "signer-access-code=access",
            FakeHttpMessageHandler.ApiOk(new { type = "cpf", success = true, error_message = "" }));

        var resource = CreateResource(handler);
        var result = await resource.ValidateAsync(
            "field-1",
            new ValidateFieldValueRequest { Value = "400.676.228-36" },
            signerAccessCode: "access");

        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task ListTypes_CallsGlobalEndpoint()
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Get, "/field-types",
            FakeHttpMessageHandler.ApiOk(new[] { new { type = "text", name = "Text" } }));

        var resource = CreateResource(handler);
        var result = await resource.ListTypesAsync();

        result.Should().ContainSingle(t => t.Type == "text");
        var sent = handler.Requests.Single();
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri!.PathAndQuery.Should().Be("/v1/field-types");
    }

    [Theory]
    [InlineData(false, "access")]
    [InlineData(true, "access")]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public async Task Validation_UsesOnlyTheSelectedCredential(bool multiple, string? accessCode)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddJsonResponse(HttpMethod.Post, "/validate",
            FakeHttpMessageHandler.ApiOk(new { type = "text", success = true }));
        handler.AddJsonResponse(HttpMethod.Post, "/validate-multiple",
            FakeHttpMessageHandler.ApiOk(new[] { new { field_id = "field-1", type = "text", success = true } }));
        using var http = FakeHttpMessageHandler.CreateClient(handler);
        var resource = new FieldResource(http, "acc", request => request.Headers.Add("X-Api-Key", "key"));

        IReadOnlyList<ValidateFieldValueItem> items = [new ValidateFieldValueItem { FieldId = "field-1", Value = "value" }];
        var request = new ValidateFieldValueRequest { Value = "value" };
        Task call = (multiple, accessCode) switch
        {
            (true, null) => resource.ValidateMultipleAsWorkspaceAsync(items),
            (true, _) => resource.ValidateMultipleAsync(items, accessCode),
            (false, null) => resource.ValidateAsWorkspaceAsync("field-1", request),
            (false, _) => resource.ValidateAsync("field-1", request, accessCode),
        };
        await call;

        var sent = handler.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.AbsolutePath.Should().Be(multiple
            ? "/v1/accounts/acc/fields/validate-multiple"
            : "/v1/accounts/acc/fields/field-1/validate");
        sent.RequestUri.Query.Should().Be(accessCode is null ? "" : "?signer-access-code=access");
        sent.Headers.Contains("X-Api-Key").Should().Be(accessCode is null);
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        var value = multiple ? body.RootElement[0] : body.RootElement;
        value.GetProperty("value").GetString().Should().Be("value");
        if (multiple) value.GetProperty("field_id").GetString().Should().Be("field-1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Validation_RejectsMissingAccessCodesInsteadOfUsingWorkspaceCredentials(string? accessCode)
    {
        var handler = new FakeHttpMessageHandler();
        var resource = new FieldResource(
            FakeHttpMessageHandler.CreateClient(handler), "acc", request => request.Headers.Add("X-Api-Key", "key"));
        await ((Func<Task>)(() => resource.ValidateAsync("field-1", new ValidateFieldValueRequest { Value = "value" }, accessCode)))
            .Should().ThrowAsync<ValidationException>();
        await ((Func<Task>)(() => resource.ValidateMultipleAsync([], accessCode)))
            .Should().ThrowAsync<ValidationException>();
        handler.Requests.Should().BeEmpty();
    }
}
