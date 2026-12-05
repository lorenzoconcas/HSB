// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Utils;

namespace Runner;

[Controller("/parameters")]
public class Parameters
{
    private Request req = null!;
    private Response res = null!;

    //example : http://localhost:8080/parameters?param1=1&param2=2&param3=3
    [Get("/")]
    private void Get()
    {
        res.SendHtmlContent($"<h1>Prova GET -> {req.Path}</h1>\nParams : {req.Parameters.DictToString()}");
    }

    [Post("/")]
    private void Post()
    {
        res.Json(req.Parameters);
    }
}
