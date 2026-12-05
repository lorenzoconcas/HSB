// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;

namespace Runner.Servlets;

public static class RegexRoute
{
    public static void Register(Configuration config)
    {
        config.Get("/regex", (Request req, Response res) =>
        {
            res.Send($@"<h1>Hi</h1><h4> regex-style route migrated to /regex, matched {req.Path}</h4>", "text/html");
        });
    }
}
