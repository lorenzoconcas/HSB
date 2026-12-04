using HSB.OpenApi.Models;

namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class ApiResponseAttribute(int statusCode, string description, Type? responseType = null)
    : Attribute
{
    public int StatusCode { get; } = statusCode;
    public string Description { get; } = description;
    public string? ResponseType { get; } = responseType?.Name;
    internal Type? BodyType { get; } = responseType;
}