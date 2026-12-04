namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class ApiParameterAttribute(string name, string description, bool required, string type)
    : Attribute
{
    public string Name { get; } = name;
    public string Description { get; } = description;
    public bool Required { get; } = required;
    public string Type { get; } = type;
}