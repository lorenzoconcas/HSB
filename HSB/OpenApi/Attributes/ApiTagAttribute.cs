namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.All)]
public class ApiTagAttribute(string tag) : Attribute
{
    
    public string Tag { get; } = tag;
}