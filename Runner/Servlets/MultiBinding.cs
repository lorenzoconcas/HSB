// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;

namespace Runner;

[Controller("")]
public class MultiBinding
{
    private Request req = null!;
    private Response res = null!;

    [Get("/multi1")]
    private void GetMulti1()
    {
        SendGet();
    }

    [Get("/multi2")]
    private void GetMulti2()
    {
        SendGet();
    }

    [Post("/multi1")]
    private void PostMulti1()
    {
        SendPost();
    }

    [Post("/multi2")]
    private void PostMulti2()
    {
        SendPost();
    }

    private void SendGet()
    {
        res.SendHtmlContent($"<h1>Hello GET -> {req.Path}</h1>");
    }

    private void SendPost()
    {
        res.SendHtmlContent($"<h1>Hello POST -> {req.Path}</h1>");
    }
}
