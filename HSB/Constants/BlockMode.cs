// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Constants;

/// <summary>
/// Defines how to block requests
/// </summary>
public enum BlockMode
{
    None, //no blocking
    AllowList, //accept only requests from ip presents in allowed_ips.txt
    BanList //bans requests from ip presents in banned_ips.txt
}
