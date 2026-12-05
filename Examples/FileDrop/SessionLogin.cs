using HSB;
using HSB.Auth;

namespace FileDrop;

/// <summary>
/// Access travels in the session cookie rather than in a bearer token: download links and the WebSocket of a browser
/// cannot add an <c>Authorization</c> header, while a cookie is sent on its own.
/// </summary>
public static class SessionLogin
{
    public const string UserKey = "user";

    public static void Enable(Configuration config)
    {
        config.Authentication.EnableBearer = false;
        config.Authentication.EnableCustom = true;

        // runs for every route marked [RequireAuth(AuthType.Custom)], the WebSocket handshake included
        config.Credentials.CustomContextValidator = request =>
        {
            // without a cookie there is no session to read, and no reason to create one
            if (!request.Cookies.ContainsKey("hsbst")) return null;

            var name = request.GetSession().GetAttribute<string>(UserKey);
            if (name == null) return null;

            // the role is read every time: a change in the database counts from the next request
            var user = App.Users.Find(name);
            return user == null ? null : new AuthContext {Username = user.Name, Roles = [user.Role]};
        };
    }
}
