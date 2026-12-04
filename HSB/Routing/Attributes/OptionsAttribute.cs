using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class OptionsAttribute(string path) : RouteAttribute(path, HttpMethod.Options)
{
}
