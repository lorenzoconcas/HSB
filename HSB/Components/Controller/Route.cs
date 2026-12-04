using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Components.Controller;

/// <summary>
/// Marks a controller method as a route. A <c>:name</c> segment of the path matches any one segment, whose value is
/// available as the parameter <c>name</c>. A method may carry several routes.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class Route(string path, HttpMethod method) : Attribute
{
    public string Path { get; } = path;
    public HttpMethod Method { get; } = method;
}
