using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class SecurityScheme(string type)
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = type;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("in")]
    public string? In { get; set; }

    [JsonPropertyName("scheme")]
    public string? Scheme { get; set; }

    [JsonPropertyName("bearerFormat")]
    public string? BearerFormat { get; set; }

    [JsonPropertyName("flows")]
    public OAuthFlow? Flows { get; set; }

    [JsonPropertyName("openIdConnectUrl")]
    public string? OpenIdConnectUrl { get; set; }
}
