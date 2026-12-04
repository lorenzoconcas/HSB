using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class GetAttribute(string path) : RouteAttribute(path, HttpMethod.Get)
{
}