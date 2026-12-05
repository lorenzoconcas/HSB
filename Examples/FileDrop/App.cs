using FileDrop.Files;
using FileDrop.Users;

namespace FileDrop;

/// <summary>The services of the application, set up once in <c>Program.cs</c>.</summary>
public static class App
{
    public static FileStore Files { get; set; } = null!;
    public static UserStore Users { get; set; } = null!;
}
