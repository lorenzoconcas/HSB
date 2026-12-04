 namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ApiSummaryAttribute(string summary) : Attribute
{
   
    public string Summary { get; } = summary;
}