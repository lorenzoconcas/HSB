namespace FileDrop.Files;

/// <summary>The uploaded files. The folder is outside <c>wwwroot</c>: they can only be reached through the routes.</summary>
public sealed class FileStore
{
    private readonly string folder;

    public FileStore(string folder)
    {
        this.folder = folder;
        Directory.CreateDirectory(folder);
    }

    /// <summary>The path of a file from the name a client sent, or null when the name is not acceptable.</summary>
    public string? PathOf(string name)
    {
        var refused = name.Length is 0 or > 200 || name.StartsWith('.') || name.IndexOfAny(['/', '\\', ':']) >= 0 ||
                      name.Any(char.IsControl) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0;
        return refused ? null : Path.Combine(folder, name);
    }

    /// <summary>A hidden file to receive an upload into: an interrupted one never shows up in the list.</summary>
    public string NewPartialPath() => Path.Combine(folder, $".{Guid.NewGuid():N}.part");

    public IEnumerable<FileInfo> List() => new DirectoryInfo(folder).GetFiles()
        .Where(file => !file.Name.StartsWith('.'))
        .OrderByDescending(file => file.LastWriteTimeUtc);
}
