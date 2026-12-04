using HSB;
using HSB.Routing;

namespace Runner;

[Controller("/htmlfromdisk")]
public class SendHTMLFile
{
    private Response res = null!;

    [Get("/")]
    private void Get()
    {
        res.SendHtmlFile("./static/main.html");
    }
}
