using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

public class PatchAttribute(string path) : RouteAttribute(path, HttpMethod.Patch)
{
}