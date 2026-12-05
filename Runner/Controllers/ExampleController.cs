// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace Runner.Controllers;

[Controller("/controller")]
public class ExampleController
{
    [Get("/")]
    protected void GetRoot(Request req, Response res)
    {
        res.Json(new {
            message = "Hello from the controller!"
        });
    }

    [Get("/:id")]
    private void GetById(Request req, Response res)
    {
        res.Json(new {
            message = $"Hello from the controller with id {req.Parameters["id"]}!"
        });
    }

    [Post("/")]
    private void Post(Request req, Response res)
    {
        res.Json(new
        {
            message = "Hello, this is a POST request!",
        });
    }
    
    [Route("/custom", HttpMethod.Put)]
    private void CustomRoute(Request req, Response res)
    {
        res.Json(new
        {
            message = "Hello, this is a custom route with PUT method!",
        });
    }
}