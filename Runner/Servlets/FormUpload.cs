// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB;
using HSB.Routing;
using HSB.Constants;

namespace Runner;

[Controller("")]
public class Form
{
    private Request req = null!;
    private Response res = null!;

    [Get("/form.html")]
    private void GetForm()
    {
        res.SendHtmlContent("<form action=\"/formupload\" method=\"post\">" +
                            "<input type=\"text\" name=\"name\" id=\"name\" placeholder=\"Your name\"></input><br>" +
                            "<input type=\"submit\" value=\"Upload\" name=\"submit\">" +
                            "</form>");
    }

    [Post("/formupload")]
    private void Upload()
    {
        if (!req.IsFormUpload())
        {
            res.SendCode(HttpCodes.FORBIDDEN);
            return;
        }

        var form = req.GetFormData();
        if (form == null)
        {
            res.SendCode(HttpCodes.INTERNAL_SERVER_ERROR);
            return;
        }

        res.SendHtmlContent($"<h1>Hello {form.Get("name")}</h1>");
    }
}
