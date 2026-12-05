// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Constants.TLS;

public enum TlsVersion
{
    NotSet = 0x0000,
    [Obsolete("TLS 1.0 is deprecated and should not be used.")]
    Tls10 = 0x0301, 
    [Obsolete("TLS 1.1 is deprecated and should not be used.")]
    Tls11 = 0x0302,
    Tls12 = 0x0303,
    Tls13 = 0x0304
}