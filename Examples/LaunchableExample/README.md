# LaunchableExample

A server compiled as a library, so that one build runs wherever the [launcher](../../Launcher/) does. Instead of
`Main` it has a public `HSBMain` method, which the launcher looks for in the DLLs next to it.

From the root of the repository:

```bash
dotnet build Launcher/Launcher.csproj -o Temp/launcher
dotnet build Examples/LaunchableExample/LaunchableExample.csproj -o Temp/example
cp Temp/example/LaunchableExample.dll Temp/example/HSB.dll Temp/launcher/
cd Temp/launcher && dotnet Launcher.dll
```

Then open <http://127.0.0.1:8080/launcher>. This server listens only on your own machine. It looks for static files in
`./static`, relative to the folder it is started from, and warns when there is none.
