namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public class ApiDescriptionAttribute(string description) : Attribute
{
   
    public string Description { get; } = description;
}