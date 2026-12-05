// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using Xunit;

namespace HSB.Tests;

public sealed class ExternalToolTests
{
    private static ProcessStartInfo Shell(string unix, string windows) => new()
    {
        FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
        Arguments = OperatingSystem.IsWindows() ? $"/C \"{windows}\"" : $"-c \"{unix}\"",
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
    };

    // openssl reports the progress of a key on stderr: enough of it used to stop the server for good
    [Fact]
    public async Task AToolThatWritesALot_Finishes()
    {
        var tool = Shell("i=0; while [ $i -lt 20000 ]; do echo progress-progress-progress >&2; echo output; i=$((i+1)); done; exit 3",
            "(for /L %i in (1,1,5000) do @(echo progress-progress-progress 1>&2 & echo output)) & exit 3");

        var exit = await Task.Run(() => SslConfiguration.RunTool(tool, TimeSpan.FromSeconds(60))).WaitAsync(TimeSpan.FromSeconds(90));

        Assert.Equal(3, exit);
    }

    [Fact]
    public void AToolThatDoesNotEnd_IsStopped()
    {
        var tool = Shell("sleep 30", "ping -n 30 127.0.0.1 >nul");

        Assert.Equal(-1, SslConfiguration.RunTool(tool, TimeSpan.FromSeconds(1)));
    }
}
