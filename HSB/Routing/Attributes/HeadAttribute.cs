using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class HeadAttribute(string path) : RouteAttribute(path, HttpMethod.Head)
{
}