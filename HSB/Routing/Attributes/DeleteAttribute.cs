using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class DeleteAttribute(string path) : RouteAttribute(path, HttpMethod.Delete)
{
}