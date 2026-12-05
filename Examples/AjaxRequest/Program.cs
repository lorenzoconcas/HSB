using HSB;
using HSB.Constants;

Configuration c = new()
{
    Port = 8080,
    Address = "",
    //only the files of this folder are public; it is found next to the program, wherever it is started from
    StaticFolderPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
};

var ajaxHandler = (Request req, Response res) =>
{
    if (req.IsAjaxRequest)
    {
        res.Send("<h1>Ajax reply</h1>");
    }
    else
    {
        res.SendCode(HttpCodes.METHOD_NOT_ALLOWED);
    }

};

c.Post("/ajax", ajaxHandler);
c.Get("/ajax", ajaxHandler);

new Server(c).Start();
