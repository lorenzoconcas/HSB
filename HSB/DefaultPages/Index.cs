// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Utils;
using HSB.Utils.HtmlUtils;

namespace HSB.DefaultPages;

internal class Index(Response res, Configuration config)
{
    public void Get()
    {
        var page = ResourceUtils.LoadResourceAsString("index.html");
        res.AddAttribute("footer", PageBuilder.GetFooterString(config));
        res.AddAttribute("favicon", PageBuilder.GetFaviconLink(config));
      

        res.SendHtmlContent(page, true);
    }
}