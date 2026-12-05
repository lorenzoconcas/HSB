// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;

namespace HSB.Tests.Samples;

/// <summary>
/// Code shown in the developer documentation. Everything here is compiled with the tests, so the documentation
/// cannot show an API that no longer exists. The documentation builder pulls the regions in by name.
/// </summary>
public static class QuickstartSamples
{
    // The bodies below are never executed: they only have to compile (the ones that run have their own tests).

    public static void HelloWorld()
    {
        #region docs:quickstart-hello
        var config = new Configuration { Port = 8080 };

        config.Get("/", (Request req, Response res) => res.Send("Hello from HSB"));

        config.Get("/json", (Request req, Response res) =>
        {
            res.Json(new { message = "ok", timestamp = DateTime.UtcNow });
        });

        new Server(config).Start();   // blocks until the server is stopped
        #endregion
    }
}
