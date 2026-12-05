using System.Reflection;
using HSB.Utils;
using HSB.Utils.HtmlUtils;

namespace HSB.DefaultPages;

internal class Index(Response res, Configuration config)
{
    public void Get()
    {
        var page = ResourceUtils.LoadResourceAsString("index.html");
        res.AddAttribute("footer", PageBuilder.GetFooterString(config));
        res.AddAttribute("favicon", PageBuilder.GetFaviconLink(config));
      

        res.SendHtmlContent(page, true);
    }
}