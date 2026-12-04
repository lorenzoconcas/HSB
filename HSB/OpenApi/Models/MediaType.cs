using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class MediaType(
    Schema schema,
    object? example = null,
    Dictionary<string, Example>? examples = null,
    Dictionary<string, Encoding>? encoding = null)
{
    [JsonPropertyName("schema")]
    public Schema Schema { get; set; } = schema;

    [JsonPropertyName("example")]
    public object? Example { get; set; } = example;

    [JsonPropertyName("examples")]
    public Dictionary<string, Example>? Examples { get; set; } = examples;

    [JsonPropertyName("encoding")]
    public Dictionary<string, Encoding>? Encoding { get; set; } = encoding;
}