// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Components;
using Xunit;

namespace HSB.Tests;

public sealed class UploadFileNameTests : IDisposable
{
    private readonly string sandbox = Path.Combine(Path.GetTempPath(), "hsb-up-" + Guid.NewGuid().ToString("N"));
    private readonly string uploads;
    private readonly string source;

    public UploadFileNameTests()
    {
        uploads = Path.Combine(sandbox, "uploads");
        Directory.CreateDirectory(uploads);
        source = Path.Combine(sandbox, "incoming.tmp");
        File.WriteAllText(source, "payload");
    }

    public void Dispose() => Directory.Delete(sandbox, true);

    private FilePart Part(string clientFileName) =>
        new("file", "form-data; name=\"file\"", clientFileName, "text/plain", source, 7, ownsTempFile: false);

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("../../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("a/b/../../../evil.txt")]
    [InlineData("/abs-evil.txt")]
    [InlineData("\\abs-evil.txt")]
    public void SaveToDisk_NeverWritesOutsideTheTargetFolder(string clientFileName)
    {
        Part(clientFileName).SaveToDisk(uploads);

        // Nothing may appear next to (or above) the uploads folder, and something must be inside it.
        Assert.DoesNotContain(Directory.GetFiles(sandbox), f => !f.EndsWith("incoming.tmp"));
        Assert.Single(Directory.GetFiles(uploads));
        Assert.False(File.Exists("/abs-evil.txt"));
    }

    [Fact]
    public void SaveToDisk_KeepsHarmlessNames()
    {
        Part("report.txt").SaveToDisk(uploads);
        Assert.True(File.Exists(Path.Combine(uploads, "report.txt")));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("")]
    [InlineData("dir/")]
    public void SaveToDisk_UnusableNames_GetAGeneratedName(string clientFileName)
    {
        Part(clientFileName).SaveToDisk(uploads);
        var saved = Assert.Single(Directory.GetFiles(uploads));
        Assert.Matches("^file_[0-9a-f]{8}\\.[A-Za-z0-9]+$", Path.GetFileName(saved));
    }

    [Theory]
    [InlineData("a.txt", "a.txt")]
    [InlineData("x/y/a.txt", "a.txt")]
    [InlineData("x\\y\\a.txt", "a.txt")]
    [InlineData("../a.txt", "a.txt")]
    [InlineData("  a.txt  ", "a.txt")]
    public void GetSafeFileName_KeepsOnlyTheLastSegment(string input, string expected)
    {
        Assert.Equal(expected, FilePart.GetSafeFileName(input));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a\0b.txt")]
    [InlineData("a\nb.txt")]
    [InlineData(null)]
    public void GetSafeFileName_RejectsUnusableNames(string? input)
    {
        Assert.Null(FilePart.GetSafeFileName(input));
    }
}

public sealed class MultipartServerTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Upload.MaxParts = 5;
        config.Upload.MaxFileSizeBytes = 2048;
        config.Upload.TempPath = Path.Combine(Path.GetTempPath(), "hsb-mp-" + Guid.NewGuid().ToString("N"));
        config.Post("/up", (Request req, Response res) => res.Send("uploaded"));
    });

    private static string Multipart(string boundary, IEnumerable<string> parts) =>
        string.Concat(parts.Select(p => $"--{boundary}\r\n{p}\r\n")) + $"--{boundary}--\r\n";

    private static string Request(string body, string contentType = "multipart/form-data; boundary=BND") =>
        $"POST /up HTTP/1.1\r\nHost: x\r\nContent-Type: {contentType}\r\nContent-Length: {System.Text.Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";

    private static string Field(int i) => $"Content-Disposition: form-data; name=\"f{i}\"\r\n\r\nv{i}";

    private static string FilePartText(int size) =>
        "Content-Disposition: form-data; name=\"file\"; filename=\"a.txt\"\r\nContent-Type: text/plain\r\n\r\n" + new string('x', size);

    [Fact]
    public async Task ValidUpload_Succeeds()
    {
        var body = Multipart("BND", [Field(1), FilePartText(100)]);
        var response = await Server.SendRawAsync(Request(body));
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("uploaded", response);
    }

    [Fact]
    public async Task TooManyParts_IsRejectedWith413()
    {
        var body = Multipart("BND", Enumerable.Range(0, 50).Select(Field));
        var response = await Server.SendRawAsync(Request(body));
        Assert.Equal(413, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task FileOverTheLimit_IsRejectedWith413()
    {
        var body = Multipart("BND", [FilePartText(5000)]);
        var response = await Server.SendRawAsync(Request(body));
        Assert.Equal(413, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task MissingBoundary_IsRejectedWith400()
    {
        var response = await Server.SendRawAsync(Request("--BND--\r\n", "multipart/form-data"));
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task TruncatedBody_DoesNotCrashTheServer()
    {
        var body = Multipart("BND", [FilePartText(100)]);
        var truncated = Request(body).Replace($"Content-Length: {body.Length}", $"Content-Length: {body.Length + 500}");
        var response = await Server.SendRawAsync(truncated, timeoutMs: 1500);
        Assert.NotEqual(200, TestServer.StatusOf(response));

        var after = await Server.SendRawAsync(Request(Multipart("BND", [Field(1)])));
        Assert.Equal(200, TestServer.StatusOf(after));
    }
}
