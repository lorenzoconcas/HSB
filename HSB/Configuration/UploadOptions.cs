// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Utils;

namespace HSB;

public sealed class UploadOptions
{
    /// <summary>How many multipart uploads can be received at the same time; more get 429.</summary>
    public int MaxConcurrentUploads { get; set; } = 10;
    /// <summary>Folder where uploaded data is stored while a request is processed. Files are deleted when the request ends.</summary>
    public string TempPath { get; set; } = "./temp";
    /// <summary>Largest single uploaded file, in bytes (the whole request must still fit Http.MaxBodySizeBytes).</summary>
    public long MaxFileSizeBytes { get; set; } = 2L * 1024L * 1024L * 1024L;
    /// <summary>Largest text field of a multipart form, in bytes.</summary>
    public long MaxFormFieldSizeBytes { get; set; } = 1024L * 1024L;
    /// <summary>Seconds a client may stay silent while an upload is being received.</summary>
    public int TimeoutSeconds { get; set; } = 300;
    /// <summary>Refuse parts whose declared Content-Type is not a valid media type.</summary>
    public bool RejectInvalidMimeType { get; set; } = true;

    /// <summary>Maximum number of parts (fields + files) in one multipart request.</summary>
    public int MaxParts { get; set; } = 1000;

    internal static UploadOptions FromJson(JsonElement json)
    {
        var options = new UploadOptions();

        if (TryGetProperty(json, "maxConcurrentUploads", out var maxConcurrentUploadsElement))
        {
            options.MaxConcurrentUploads = maxConcurrentUploadsElement.GetInt32();
        }

        if (TryGetProperty(json, "tempPath", out var tempPathElement))
        {
            options.TempPath = tempPathElement.GetString() ?? options.TempPath;
        }

        if (TryGetProperty(json, "maxFileSize", out var maxFileSizeElement))
        {
            options.MaxFileSizeBytes = ReadByteValue(maxFileSizeElement, options.MaxFileSizeBytes);
        }

        if (TryGetProperty(json, "maxFormFieldSize", out var maxFormFieldSizeElement))
        {
            options.MaxFormFieldSizeBytes = ReadByteValue(maxFormFieldSizeElement, options.MaxFormFieldSizeBytes);
        }

        if (TryGetProperty(json, "timeout", out var timeoutElement))
        {
            options.TimeoutSeconds = timeoutElement.GetInt32();
        }

        if (TryGetProperty(json, "maxParts", out var maxPartsElement))
        {
            options.MaxParts = maxPartsElement.GetInt32();
        }

        if (TryGetProperty(json, "rejectInvalidMimeType", out var rejectInvalidMimeTypeElement))
        {
            options.RejectInvalidMimeType = rejectInvalidMimeTypeElement.GetBoolean();
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        MaxConcurrentUploads = Math.Max(1, MaxConcurrentUploads);
        TempPath = string.IsNullOrWhiteSpace(TempPath) ? "./temp" : TempPath;
        MaxFileSizeBytes = Math.Max(Configuration.KILOBYTE, MaxFileSizeBytes);
        MaxFormFieldSizeBytes = Math.Max(1024L, MaxFormFieldSizeBytes);
        TimeoutSeconds = Math.Max(5, TimeoutSeconds);
        MaxParts = Math.Max(1, MaxParts);
    }

    private static bool TryGetProperty(JsonElement json, string camelName, out JsonElement value)
    {
        // The serializer writes "MaxBodySizeBytes" and "KeepAliveTimeoutSeconds"; hand-written files use the short
        // "maxBodySize" / "keepAliveTimeout". Both work, in any letter case.
        return JsonUtils.Find(json, camelName, out value) ||
               JsonUtils.Find(json, camelName + "Bytes", out value) ||
               JsonUtils.Find(json, camelName + "Seconds", out value);
    }

    private static long ReadByteValue(JsonElement value, long fallbackValue)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => SizeUtils.ParseBytes(value.GetString(), fallbackValue),
            JsonValueKind.Number => value.TryGetInt64(out var numericValue) ? numericValue : fallbackValue,
            _ => fallbackValue
        };
    }
}
