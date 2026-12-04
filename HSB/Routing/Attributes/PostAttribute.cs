using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class PostAttribute(string path) : RouteAttribute(path, HttpMethod.Post)
{
}