using HSB;
using HSB.Routing;
using HSB.Constants;

namespace Runner.TestRunnerClasses;

[Controller("/auth")]
public class PostWithAuth
{
    private Response res = null!;

    [Get("/")]
    private void Get()
    {
        res.SendCode(HttpCodes.NOT_IMPLEMENTED);
    }

    [Post("/")]
    private void Post()
    {
        res.SendCode(HttpCodes.NOT_IMPLEMENTED);
    }
}
