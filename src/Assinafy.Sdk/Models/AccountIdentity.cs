using System.Text.Json.Serialization;

namespace Assinafy.Sdk.Models;

/// <summary>Address of the person or company behind the workspace.</summary>
public sealed record AccountIdentityAddress
{
    /// <summary>Street name.</summary>
    [JsonPropertyName("line1")]
    public string? Line1 { get; init; }

    /// <summary>Additional address details.</summary>
    [JsonPropertyName("line2")]
    public string? Line2 { get; init; }

    /// <summary>Street number.</summary>
    [JsonPropertyName("house_number")]
    public string? HouseNumber { get; init; }

    /// <summary>Neighborhood.</summary>
    [JsonPropertyName("neighborhood")]
    public string? Neighborhood { get; init; }

    /// <summary>City.</summary>
    [JsonPropertyName("city")]
    public string? City { get; init; }

    /// <summary>State.</summary>
    [JsonPropertyName("state")]
    public string? State { get; init; }

    /// <summary>Postal code.</summary>
    [JsonPropertyName("postal_code")]
    public string? PostalCode { get; init; }
}

/// <summary>Workspace identity. All fields may be null before the first save.</summary>
public sealed record AccountIdentity
{
    /// <summary>Resource discriminator when returned by the API.</summary>
    [JsonPropertyName("resource")]
    public string? Resource { get; init; }

    /// <summary>Identity identifier.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>Personal or trading name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>CPF or CNPJ, including alphanumeric CNPJs.</summary>
    [JsonPropertyName("taxpayer_id")]
    public string? TaxpayerId { get; init; }

    /// <summary>Contact phone number.</summary>
    [JsonPropertyName("phone_number")]
    public string? PhoneNumber { get; init; }

    /// <summary>Contact email.</summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>Municipal registration.</summary>
    [JsonPropertyName("municipal_inscription")]
    public string? MunicipalInscription { get; init; }

    /// <summary>State registration.</summary>
    [JsonPropertyName("state_inscription")]
    public string? StateInscription { get; init; }

    /// <summary>Legal company name.</summary>
    [JsonPropertyName("company")]
    public string? Company { get; init; }

    /// <summary>Postal address.</summary>
    [JsonPropertyName("address")]
    public AccountIdentityAddress? Address { get; init; }

    /// <summary>Creation time in ISO 8601 format.</summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; init; }

    /// <summary>Last change in ISO 8601 format.</summary>
    [JsonPropertyName("updated_at")]
    public string? UpdatedAt { get; init; }
}

/// <summary>The first save requires name, taxpayer ID, phone, email and an address with street, number, neighborhood and postal code. Later saves accept partial changes.</summary>
public sealed class UpdateAccountIdentityRequest
{
    /// <summary>Personal or trading name.</summary>
    public string? Name { get; set; }

    /// <summary>CPF or CNPJ, including alphanumeric CNPJs.</summary>
    public string? TaxpayerId { get; set; }

    /// <summary>Contact phone number.</summary>
    public string? PhoneNumber { get; set; }

    /// <summary>Contact email.</summary>
    public string? Email { get; set; }

    /// <summary>Municipal registration.</summary>
    public string? MunicipalInscription { get; set; }

    /// <summary>State registration.</summary>
    public string? StateInscription { get; set; }

    /// <summary>Legal company name.</summary>
    public string? Company { get; set; }

    /// <summary>Postal address.</summary>
    public AccountIdentityAddress? Address { get; set; }
}
