// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace Runner;

[Controller("")]
public class StaticFileRoutes
{
    private Response res = null!;

    [Get("/associatedfile1")]
    private void OneMethod()
    {
        res.SendHtmlFile("./static/main.html");
    }

    [Get("/associatedfile2")]
    private void MultipleMethodsGet()
    {
        SendMainHtml();
    }

    [Route("/associatedfile2", HttpMethod.Trace)]
    private void MultipleMethodsTrace()
    {
        SendMainHtml();
    }

    [Get("/associatedfile4")]
    private void MultipleRoutes()
    {
        SendMainHtml();
    }

    private void SendMainHtml()
    {
        res.SendHtmlFile("./static/main.html");
    }
}
