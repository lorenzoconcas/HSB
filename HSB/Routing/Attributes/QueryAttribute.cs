using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

/// <summary>
/// Declares a safe, idempotent HTTP QUERY route whose query is supplied in the request body.
/// </summary>
public class QueryAttribute(string path) : RouteAttribute(path, HttpMethod.Query)
{
}
