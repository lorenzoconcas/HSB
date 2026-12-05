// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using Runner.Models;

namespace Runner;

[Controller("/json")]
public class JsonResponse
{
    private Response res = null!;

    [Get("/")]
    private void Get()
    {
        res.Json(new SimpleObject());
    }

    [Post("/")]
    private void Post()
    {
        res.JsonText("{\"success\":true}");
    }
}
