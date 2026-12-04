using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class PutAttribute(string path) : RouteAttribute(path, HttpMethod.Put)
{
}