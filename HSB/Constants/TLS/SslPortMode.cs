// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Constants.TLS;

/// <summary>
/// This enum is used to determine if the server should listen on a single port for both HTTP and HTTPS or if it should listen on two different ports
/// Note that when SSL is not set this setting is ignored (and is considered analog to a single port)
/// </summary>
public enum SslPortMode{
    SinglePort, //One port for both HTTP and HTTPS, note that at the moment if SSL is enabled we cannot determine if the content of an HTTP request
    DualPort, //One for the SSL and one for the plain HTTP
}