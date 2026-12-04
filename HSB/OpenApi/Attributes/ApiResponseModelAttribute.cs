namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = false)]
public class ApiResponseModelAttribute(string? name = null) : Attribute
{
   
    public string? Name { get; } = name;
}