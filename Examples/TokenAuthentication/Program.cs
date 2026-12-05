using HSB;
using HSB.Routing;
using HSB.Auth;
using HSB.Utils;

var c = new Configuration();

c.Authentication.EnableBearer = true;
c.Credentials.AddBasicUser("admin", "password123", ["admin"]);
// a fixed token for the demo: without a lifetime it would stop working after 24 hours
c.Credentials.AddBearerToken("demo-admin-token", "admin", ["admin"], lifetime: Timeout.InfiniteTimeSpan);

new Server(c).Start();
