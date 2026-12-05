using Microsoft.Data.Sqlite;

namespace FileDrop.Users;

public static class Roles
{
    public const string Admin = "admin";
    public const string Guest = "guest";
}

public sealed record User(string Name, string Role);

/// <summary>
/// The users, in a SQLite file. Requests run in parallel and a SQLite connection is not meant to be used by several
/// threads at once, so every operation opens its own (they are pooled, so this is cheap).
/// </summary>
public sealed class UserStore
{
    private readonly string connectionString;

    // checked against when the name does not exist, so that both failures take the same time
    private readonly (byte[] Hash, byte[] Salt) nobody = Passwords.Create("nobody");

    public UserStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        connectionString = new SqliteConnectionStringBuilder {DataSource = path}.ToString();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              create table if not exists users (
                                  name text    primary key collate nocase,
                                  hash blob    not null,
                                  salt blob    not null,
                                  role text    not null
                              )
                              """;
        command.ExecuteNonQuery();
    }

    /// <summary>Adds a user; the first one is the administrator. Null when the name is taken.</summary>
    public User? Add(string name, string password)
    {
        var (hash, salt) = Passwords.Create(password);

        using var connection = Open();
        using var command = connection.CreateCommand();
        // one statement: two people registering at once cannot both find the table empty
        command.CommandText = """
                              insert into users (name, hash, salt, role)
                              values ($name, $hash, $salt, case when exists (select 1 from users) then $guest else $admin end)
                              on conflict (name) do nothing
                              returning role
                              """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$hash", hash);
        command.Parameters.AddWithValue("$salt", salt);
        command.Parameters.AddWithValue("$admin", Roles.Admin);
        command.Parameters.AddWithValue("$guest", Roles.Guest);

        return command.ExecuteScalar() is string role ? new User(name, role) : null;
    }

    public User? Find(string name) => Read(name)?.User;

    /// <summary>The user with this name and password, or null.</summary>
    public User? Verify(string name, string password)
    {
        var found = Read(name);
        var (hash, salt) = found == null ? nobody : (found.Value.Hash, found.Value.Salt);
        return Passwords.Matches(password, hash, salt) ? found?.User : null;
    }

    private (User User, byte[] Hash, byte[] Salt)? Read(string name)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        // values travel as parameters, never glued into the SQL text
        command.CommandText = "select name, role, hash, salt from users where name = $name";
        command.Parameters.AddWithValue("$name", name);

        using var reader = command.ExecuteReader();
        return reader.Read()
            ? (new User(reader.GetString(0), reader.GetString(1)), reader.GetFieldValue<byte[]>(2), reader.GetFieldValue<byte[]>(3))
            : null;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }
}
