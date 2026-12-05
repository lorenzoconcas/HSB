// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Constants;
using HSB.Utils;

namespace HSB;

// The IP allow and ban lists (Configuration.BlockMode): a fixed step in front of the middleware.
public partial class Server
{
    private ValueTask ApplyIpFilterAsync(RequestContext context, MiddlewareNext next)
    {
        var reason = RefusalReason(context.Request.ClientIp);
        if (reason == null)
        {
            return next();
        }

        _config.Log.Warning($"Request from {context.Request.ClientIp} refused by the IP filter ({reason})");
        if (_config.Security.Headers.Enabled)
        {
            _ = ApplySecurityHeadersAsync(context, static () => ValueTask.CompletedTask);
        }

        new Error(context.Response, _config, "Forbidden", HttpCodes.FORBIDDEN).Throw();
        return ValueTask.CompletedTask;
    }

    /// <summary>Why the client is refused, or null if it may go on.</summary>
    private string? RefusalReason(string clientIp)
    {
        var permanent = _config.PermanentIpList.Any(ip => ip == clientIp);
        switch (_config.BlockMode)
        {
            case BlockMode.None:
                return null;
            case BlockMode.BanList:
                if (permanent)
                {
                    return "permanently banned";
                }

                // A missing banned_ips.txt means "nobody banned yet".
                return IpListStore.Contains("./banned_ips.txt", clientIp) ? "banned" : null;
            case BlockMode.AllowList:
                if (permanent)
                {
                    return null;
                }

                // Fail closed: an allow list that cannot be read must not turn into "allow everyone".
                if (!IpListStore.Exists("./allowed_ips.txt"))
                {
                    return "allowed_ips.txt is missing: only PermanentIpList is allowed";
                }

                return IpListStore.Contains("./allowed_ips.txt", clientIp) ? null : "not in the allow list";
            default:
                return $"unknown BlockMode {(int) _config.BlockMode}";
        }
    }

    private bool ListFilesRequested => _config.ListFiles || Environment.GetCommandLineArgs().Contains("--listFiles");
}
