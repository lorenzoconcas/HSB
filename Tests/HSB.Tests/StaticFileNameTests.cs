// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

public sealed class StaticFileNameTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hsb-names").FullName;

    public StaticFileNameTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "private"));
        File.WriteAllText(Path.Combine(root, "my file.txt"), "SPACE");
        File.WriteAllText(Path.Combine(root, "città.txt"), "ACCENT");
        File.WriteAllText(Path.Combine(root, "private", "a.txt"), "SECRET");
    }

    public void Dispose() => Directory.Delete(root, true);

    [Theory]
    [InlineData(false, "/my%20file.txt", 200)]
    [InlineData(false, "/citt%C3%A0.txt", 200)]
    [InlineData(false, "/%70rivate/a.txt", 404)]
    [InlineData(false, "/private%2Fa.txt", 404)]
    [InlineData(true, "/my%20file.txt", 200)]
    [InlineData(true, "/%70rivate/a.txt", 404)]
    [InlineData(true, "/private%2fa.txt", 404)]
    public async Task NamesAreDecoded_ButNotGivenASecondSpelling(bool listFiles, string path, int status)
    {
        var server = TestServer.Start(config =>
        {
            config.StaticFolderPath = root;
            config.ListFiles = listFiles;
        });

        var reply = await server.SendRawAsync($"GET {path} HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(status, TestServer.StatusOf(reply));
    }

    [Fact]
    public void AMissingStaticFolder_IsReportedAtStartUp()
    {
        var warnings = new List<string>();
        using var server = new Server(new Configuration
        {
            HideBranding = true,
            StaticFolderPath = Path.Combine(root, "nowhere"),
            Log = {Sink = (level, message) => { if (level == Constants.LogLevel.Warning) warnings.Add(message); }}
        });

        Assert.Contains(warnings, warning => warning.Contains("nowhere"));
    }
}
