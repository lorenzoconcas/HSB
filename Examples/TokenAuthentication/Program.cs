using HSB;
using HSB.Components.Controller;
using HSB.Modules;
using HSB.Utils;

var c = new Configuration();

c.Authentication.EnableBearer = true;
c.Credentials.AddBasicUser("admin", "password123", ["admin"]);
c.Credentials.AddBearerToken("demo-admin-token", "admin", ["admin"]);

new Server(c).Start();
