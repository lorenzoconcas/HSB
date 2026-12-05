// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.OpenApi.Models;
using HSB.Utils;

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
    /// Whether the OpenAPI document is generated, served and written to disk. Off by default, because it lists every
    /// route of the server: <c>SwaggerOnly</c> serves it with a Swagger page, <c>Full</c> also writes the file.
    /// </summary>
    public Mode Mode { get; set; } = Mode.Disabled;
    
    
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

    /// <summary>Reads <c>Mode</c> (name or number), <c>Path</c> and <c>FilePath</c>; the rest is set in code.</summary>
    internal static OpenApiSettings FromJson(JsonElement json)
    {
        var result = new OpenApiSettings();

        if (JsonUtils.Find(json, nameof(Mode), out var mode) && mode.ValueKind != JsonValueKind.Null)
        {
            var text = mode.ValueKind == JsonValueKind.Number ? mode.GetRawText() : mode.GetString();
            if (!Enum.TryParse<Mode>(text, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                throw new InvalidDataException($"Unknown OpenApi mode '{text}' (use \"Disabled\", \"SwaggerOnly\", \"FileOnly\" or \"Full\")");
            }

            result.Mode = parsed;
        }

        if (JsonUtils.Find(json, nameof(Path), out var path) && path.ValueKind == JsonValueKind.String)
        {
            result.Path = path.GetString()!;
        }

        if (JsonUtils.Find(json, nameof(FilePath), out var filePath) && filePath.ValueKind == JsonValueKind.String)
        {
            result.FilePath = filePath.GetString()!;
        }

        return result;
    }
}