using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class RequestBody(Dictionary<string, MediaType> content, bool? required = null)
{
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("content")]
    public Dictionary<string, MediaType> Content { get; set; } = content;

    [JsonPropertyName("required")]
    public bool? Required { get; set; } = required;

    [JsonPropertyName("$ref")]
    public string? Ref { get; set; }
}