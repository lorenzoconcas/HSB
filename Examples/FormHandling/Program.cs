using System.Net;
using HSB;
using HSB.Constants;
Configuration c = new();

c.Get("/", (Request req, Response res) =>
{
    //send a complex form
    var html = "<html><head></head><body>" +
                "<form action='/form' method='POST'>" +
               "<input type='text' name='name' placeholder='name' />" +
               "<input type='text' name='surname' placeholder='surname' />" +
               "<input type='submit' value='send' />" +
               "</form>" +
               "</body></html>";
    res.SendHtmlContent(html);
});

c.Post("/form", (Request req, Response res) =>
{
    if (!req.IsFormUpload())
    {
        res.SendCode(HttpCodes.BAD_REQUEST);
        return;
    }
    var form = req.GetFormData();
    if (form == null)
    {
        res.Redirect("/");
        return;
    }
    //read form data
    var name = form.Get("name");
    var surname = form.Get("surname");
    //what a visitor typed is encoded before it goes into the page, so it is shown as text and never run
    res.SendHtmlContent($"<h1>Hello {WebUtility.HtmlEncode(name)} {WebUtility.HtmlEncode(surname)}</h1>");
});


new Server(c).Start();