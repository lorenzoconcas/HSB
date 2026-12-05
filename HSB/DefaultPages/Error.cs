// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Utils.HtmlUtils;

namespace HSB;

internal class Error(Response res, Configuration config, string errorMessage, int errorCode)
{
    public void Throw()
    {
        var reason = HttpUtils.StatusCodeAsString(errorCode);
        var builder = new PageBuilder($"{errorCode} {reason}");

        builder.AddErrorCard(errorCode, reason, BuildSafeMessage(), PageBuilder.GetFooterString(config));

        res.SendHtmlContent(builder.Render(PageBuilder.GetFaviconLink(config)), statusCode: errorCode);
    }

    /// <summary>
    /// The message is HTML-encoded (it may carry request data) and, for 5xx errors, replaced by a generic text
    /// unless debug is enabled, so stack traces and internal paths are never sent to clients by default.
    /// The full exception is always logged server-side by the caller.
    /// </summary>
    private string BuildSafeMessage()
    {
        if (errorCode >= 500 && !config.Log.Enabled)
        {
            return "An internal error occurred while elaborating the request";
        }

        return System.Net.WebUtility.HtmlEncode(errorMessage).Replace("\n", "<br>");
    }
}
