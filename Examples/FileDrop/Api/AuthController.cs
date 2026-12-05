using FileDrop.Users;
using HSB;
using HSB.Auth;
using HSB.Constants;
using HSB.OpenApi.Attributes;
using HSB.Routing;

namespace FileDrop.Api;

[Controller("/auth")]
public class AuthController
{
    private const int MinPassword = 8;
    private const int MaxName = 40;

    [Post("/register")]
    [Throttled]
    [ApiSummary("Create an account; the first one is the administrator")]
    [ApiResponse(201, "Created")]
    [ApiResponse(400, "Empty name or short password")]
    [ApiResponse(409, "The name is taken")]
    public void Register(
        [NamedParameter("username", required: true, body: true)] string username,
        [NamedParameter("password", required: true, body: true)] string password,
        Response res)
    {
        username = username?.Trim() ?? "";
        if (username.Length is 0 or > MaxName || username.Any(char.IsControl) || password is not {Length: >= MinPassword})
        {
            res.Json(new {error = $"choose a name, and a password of at least {MinPassword} characters"}, HttpCodes.BAD_REQUEST);
            return;
        }

        var user = App.Users.Add(username, password);
        if (user == null)
        {
            res.Json(new {error = "this name is taken"}, HttpCodes.CONFLICT);
            return;
        }

        res.Json(Describe(user), HttpCodes.CREATED);
    }

    [Post("/login")]
    [Throttled]
    [ApiSummary("Log in; the answer sets the session cookie")]
    [ApiResponse(200, "Logged in")]
    [ApiResponse(401, "Wrong name or password")]
    public void Login(
        [NamedParameter("username", required: true, body: true)] string username,
        [NamedParameter("password", required: true, body: true)] string password,
        Request req, Response res)
    {
        var user = App.Users.Verify(username?.Trim() ?? "", password ?? "");
        if (user == null)
        {
            // the same answer for an unknown name and a wrong password
            res.Json(new {error = "wrong user name or password"}, HttpCodes.UNAUTHORIZED);
            return;
        }

        // a new session id for who has just logged in: one known before the login is worth nothing
        var session = req.RegenerateSession();
        session.SetAttribute(SessionLogin.UserKey, user.Name);
        res.Json(Describe(user));
    }

    [Get("/me")]
    [RequireAuth(AuthType.Custom)]
    [ApiSummary("Who is logged in")]
    public void Me(Request req, Response res)
    {
        var caller = req.GetAuthContext()!;
        res.Json(new {username = caller.Username, role = caller.Roles[0]});
    }

    [Post("/logout")]
    [ApiSummary("Log out")]
    [ApiResponse(204, "The session is over")]
    public void Logout(Request req, Response res)
    {
        req.DestroySession(); // before answering: the answer carries the removal of the cookie
        res.SendCode(HttpCodes.NO_CONTENT);
    }

    // the login, /me and the page agree on one shape
    private static object Describe(User user) => new {username = user.Name, role = user.Role};
}
