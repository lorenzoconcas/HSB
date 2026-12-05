// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Constants;

namespace Runner.TestRunnerClasses;

[Controller("/auth")]
public class PostWithAuth
{
    private Response res = null!;

    [Get("/")]
    private void Get()
    {
        res.SendCode(HttpCodes.NOT_IMPLEMENTED);
    }

    [Post("/")]
    private void Post()
    {
        res.SendCode(HttpCodes.NOT_IMPLEMENTED);
    }
}
