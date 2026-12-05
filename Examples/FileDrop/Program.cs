using FileDrop;
using FileDrop.Files;
using FileDrop.Users;
using HSB;
using HSB.OpenApi;

// FileDrop: a drop box for files on your network.
//   dotnet run                          http://127.0.0.1:8090, this machine only
//   dotnet run -- --lan                 reachable by the other devices of the network
//   dotnet run -- --port 9000 --data ./drop

string? Option(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

var data = Path.GetFullPath(Option("--data") ?? Path.Combine(AppContext.BaseDirectory, "data"));

// controllers are created for every request: what they share lives here
App.Files = new FileStore(Path.Combine(data, "files"));
App.Users = new UserStore(Path.Combine(data, "filedrop.db"));

var config = new Configuration
{
    Address = args.Contains("--lan") ? "" : "127.0.0.1",
    Port = ushort.Parse(Option("--port") ?? "8090"),
    // next to the program, so it is found from whatever folder the program is started
    StaticFolderPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
};

// the Swagger page at /api, without writing openapi.json into the current folder
config.OpenApi.Mode = Mode.SwaggerOnly;

SessionLogin.Enable(config);
config.Use(LoginThrottle.Create(attemptsPerMinute: 10));

new Server(config).Start();
