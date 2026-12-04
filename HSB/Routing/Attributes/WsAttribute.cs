namespace HSB.Routing;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class WsAttribute(string path) : Attribute
{
    public string Path { get; } = path;
}
