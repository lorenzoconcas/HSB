// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;

namespace HSB.Utils;

internal static class CliUtils
{
    public static void PrintLogo()
    {
        Terminal.Write("Welcome to ");
        Terminal.Write("H", BgColor.Default, FgColor.Red);
        Terminal.Write("S", BgColor.Default, FgColor.Green);
        Terminal.Write("B", BgColor.Default, FgColor.Blue);
        Terminal.Write("-", BgColor.Default, FgColor.White);
        Terminal.Write("#", BgColor.Default, FgColor.Yellow);
        Terminal.Write(" (Http Server Boxed)");
        Terminal.Write($" v{VersionInfo.Current}");
        Terminal.WriteLine($" - PID {Environment.ProcessId}");
    }
}