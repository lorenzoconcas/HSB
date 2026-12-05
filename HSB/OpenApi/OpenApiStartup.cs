// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Components;
using HSB.Utils;

namespace HSB.OpenApi;

/// <summary>Builds the OpenAPI document and registers its endpoints, once, when the server is created.</summary>
internal static class OpenApiStartup
{
    private static readonly object FileWriteLock = new();

    public static void Run(Configuration config)
    {
        if (config.OpenApi.Mode is Mode.Disabled)
        {
            return;
        }

        OpenApiBuilder.BuildOpenApiYaml(config);

        if (config.OpenApi.Mode is Mode.Full or Mode.FileOnly)
        {
            // The file is a convenience copy (the endpoints serve the document from memory), so a locked or
            // read-only target must never stop the server from starting; several servers in one process
            // (tests, multi-host setups) share the same default path, hence the lock.
            try
            {
                lock (FileWriteLock)
                {
                    File.WriteAllText(config.OpenApi.FilePath,
                        config.GetSharedObject("openapi.json") as string);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                config.Log.Warning($"Could not write {config.OpenApi.FilePath}: {e.Message}");
            }
        }

        if (config.OpenApi.Mode is Mode.SwaggerOnly or Mode.Full)
        {
            SetEndpoints(config);
        }
    }

    private static void SetEndpoints(Configuration configuration)
    {
        configuration.Get("/openapi.json", (Request request, Response res) =>
        {
            var openApiJson = configuration.GetSharedObject("openapi.json");
            res.SendObject(openApiJson, "openapi.json", 200, "application/json");
            //send the openapi.yaml file
            //res.SendFile("openapi.json", "application/json");
        });
        configuration.Get(configuration.OpenApi.Path, (Request Request, HSB.Response res) =>
        {
            var page = ResourceUtils.LoadResource<string>("swagger_ui.html") ??
                       throw new Exception("Resource not found");
            res.SendHtmlContent(page);
        });
    }
}