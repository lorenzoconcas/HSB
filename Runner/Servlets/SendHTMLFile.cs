// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;

namespace Runner;

[Controller("/htmlfromdisk")]
public class SendHTMLFile
{
    private Response res = null!;

    [Get("/")]
    private void Get()
    {
        res.SendHtmlFile("./static/main.html");
    }
}
