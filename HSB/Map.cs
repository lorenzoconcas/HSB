using System.Reflection;
using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

internal struct ExpressMap(string path, HttpMethod httpMethod, Delegate @delegate)
{
    public string Path = path;
    public HttpMethod HttpMethod = httpMethod;
    public Delegate Delegate = @delegate;
}


/// <summary>A route as the OpenAPI document sees it.</summary>
internal struct RoutableMethod
{
    public string Path;
    public HttpMethod HttpMethod;
    public MethodInfo? MethodInfo;
    public Delegate? Delegate;
}

internal struct Map
{
    public string Path;
    public Type? Class;
    
    public List<RoutableMethod> SubRoutes;
}
