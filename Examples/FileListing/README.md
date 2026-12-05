# FileListing

A file server for development, like `python -m http.server`: folders without an index page show the list of their
files.

```bash
dotnet run          # open http://localhost:8080
```

`config.ListFiles = true` switches it on; any HSB program also accepts the `--listFiles` argument. The files come from
`StaticFolderPath` or, as here, from the current folder.

**Never use it in production, and mind where you start it:** everything in that folder can be downloaded by whoever
reaches the port, which by default means your whole network.

To make a single executable of it:

```bash
dotnet publish -c Release -r osx-arm64 -p:PublishSingleFile=true    # or linux-x64, win-x64, ...
```
