// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.OpenApi.Models;

namespace HSB.OpenApi;


public enum Mode
{
    Disabled,
    SwaggerOnly,
    FileOnly,
    Full
}



public class OpenApiSettings
{
    /// <summary>
    /// Set OpenApi mode. This determines how and if the OpenAPI documentation will be generated and served.
    /// </summary>
    public Mode Mode { get; set; } = Mode.Full;
    
    
    /// <summary>
    /// Path to access the Swagger Page. This is the path where the OpenAPI JSON will be served.
    /// </summary>
    public string Path { get; set; } = "/api";
    /// <summary>
    /// Path of the openapi.json file. This is the path on disk where the file will be saved
    /// </summary>
    public string FilePath { get; set; } = "openapi.json";
    
    
    /// <summary>
    /// Basic info about the Backend
    /// </summary>
    public Info? Info { get; set; }
}