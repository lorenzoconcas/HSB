using System.Reflection;
using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

internal enum RoutableMethodType
{
    Method,
    Delegate
}


internal struct ExpressMap(string path, HttpMethod httpMethod, Delegate @delegate)
{
    public string Path = path;
    public HttpMethod HttpMethod = httpMethod;
    public Delegate Delegate = @delegate;
}


internal struct RoutableMethod
{
    public string Path;
    public HttpMethod HttpMethod;
    public MethodInfo? MethodInfo;
    public Delegate? Delegate;
    internal bool HasRouteParameters;
    internal string[]? PathSegments;

    public bool IsValid => !string.IsNullOrEmpty(Path) && MethodInfo != null;
    public RoutableMethodType Type => MethodInfo != null ? RoutableMethodType.Method : RoutableMethodType.Delegate;
}

internal struct Map
{
    public string Path;
    public Type? Class;
    
    public List<RoutableMethod> SubRoutes;
}
