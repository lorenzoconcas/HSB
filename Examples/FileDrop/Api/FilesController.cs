using FileDrop.Users;
using HSB;
using HSB.Auth;
using HSB.Constants;
using HSB.OpenApi.Attributes;
using HSB.Routing;

namespace FileDrop.Api;

/// <summary>Everybody logged in can list and download; only administrators can change the files.</summary>
[Controller("/api/files")]
public class FilesController
{
    private const long MaxUpload = 5L * 1024 * 1024 * 1024;

    [Get("/")]
    [RequireAuth(AuthType.Custom, Roles = [Roles.Admin, Roles.Guest])]
    [ApiSummary("The files, newest first")]
    public void List(Response res) =>
        res.Json(App.Files.List().Select(file => new {name = file.Name, size = file.Length, modified = file.LastWriteTimeUtc}));

    [Get("/:name")]
    [RequireAuth(AuthType.Custom, Roles = [Roles.Admin, Roles.Guest])]
    [ApiSummary("Download a file")]
    public void Download(Request req, Response res)
    {
        var path = App.Files.PathOf(req.Parameters["name"]);
        if (path == null || !File.Exists(path))
        {
            res.Json(new {error = "no such file"}, HttpCodes.NOT_FOUND);
            return;
        }

        // always an attachment: a page somebody uploaded must not run as part of this site
        res.SendFile(path, "application/octet-stream", customHeaders: new Dictionary<string, string>
        {
            ["Content-Disposition"] = $"attachment; filename*=UTF-8''{Uri.EscapeDataString(Path.GetFileName(path))}",
            ["X-Content-Type-Options"] = "nosniff"
        });
    }

    // the body of the request is the file: no multipart, and it goes to disk while it arrives
    [Put("/:name")]
    [RequireAuth(AuthType.Custom, Roles = [Roles.Admin])]
    [StreamBody(MaxBytes = MaxUpload)]
    [ApiSummary("Upload a file: the body is its content")]
    [ApiResponse(201, "Stored")]
    [ApiResponse(409, "A file with this name exists")]
    public async Task Upload(Request req, Response res, Configuration config)
    {
        var path = App.Files.PathOf(req.Parameters["name"]);
        if (path == null)
        {
            res.Json(new {error = "this name is not allowed"}, HttpCodes.BAD_REQUEST);
            return;
        }

        var partial = App.Files.NewPartialPath();
        try
        {
            await using (var file = File.Create(partial))
            {
                await req.BodyStream.CopyToAsync(file);
            }

            try
            {
                File.Move(partial, path); // never overwrites, also when two uploads race for a name
            }
            catch (IOException) when (File.Exists(path))
            {
                res.Json(new {error = "a file with this name exists"}, HttpCodes.CONFLICT);
                return;
            }
        }
        finally
        {
            File.Delete(partial); // nothing to do after a successful move
        }

        res.Json(new {name = Path.GetFileName(path)}, HttpCodes.CREATED);
        await EventsController.FilesChanged(config);
    }

    [Delete("/:name")]
    [RequireAuth(AuthType.Custom, Roles = [Roles.Admin])]
    [ApiSummary("Delete a file")]
    [ApiResponse(204, "Deleted")]
    public async Task Remove(Request req, Response res, Configuration config)
    {
        var path = App.Files.PathOf(req.Parameters["name"]);
        if (path == null || !File.Exists(path))
        {
            res.Json(new {error = "no such file"}, HttpCodes.NOT_FOUND);
            return;
        }

        File.Delete(path);
        res.SendCode(HttpCodes.NO_CONTENT);
        await EventsController.FilesChanged(config);
    }
}
