// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO.Compression;
using System.Globalization;

namespace HSB;

// Response compression: content-coding negotiation and the compressed body.
public partial class Response
{
    private enum ContentCoding
    {
        None,
        Gzip,
        Brotli
    }

    /// <summary>
    /// Picks the content coding for a response of the given type and size, honouring <c>Accept-Encoding</c> with
    /// its q-values (a coding with q=0 is refused; <c>*</c> accepts both). Brotli wins over gzip on a tie.
    /// </summary>
    private ContentCoding SelectCoding(string mimeType, long size)
    {
        var options = config.Compression;
        if (!options.Enabled || size < options.MinSizeBytes || !options.IsCompressible(mimeType))
        {
            return ContentCoding.None;
        }

        if (!request.Headers.TryGetValue("Accept-Encoding", out var acceptEncoding))
        {
            return ContentCoding.None;
        }

        double brotli = -1, gzip = -1, any = -1;
        foreach (var part in acceptEncoding.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            var quality = 1.0;
            foreach (var parameter in pieces.Skip(1))
            {
                if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                    double.TryParse(parameter[2..], NumberStyles.Float, CultureInfo.InvariantCulture, out var q))
                {
                    quality = q;
                }
            }

            switch (pieces[0].ToLowerInvariant())
            {
                case "br": brotli = quality; break;
                case "gzip" or "x-gzip": gzip = quality; break;
                case "*": any = quality; break;
            }
        }

        if (brotli < 0) brotli = any;
        if (gzip < 0) gzip = any;

        if (brotli <= 0 && gzip <= 0)
        {
            return ContentCoding.None;
        }

        return brotli >= gzip ? ContentCoding.Brotli : ContentCoding.Gzip;
    }

    private static string CodingName(ContentCoding coding) => coding == ContentCoding.Brotli ? "br" : "gzip";

    private byte[] Compress(byte[] data, ContentCoding coding)
    {
        using var output = new MemoryStream();
        using (Stream encoder = coding == ContentCoding.Brotli
                   ? new BrotliStream(output, config.Compression.Level, leaveOpen: true)
                   : new GZipStream(output, config.Compression.Level, leaveOpen: true))
        {
            encoder.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }

    /// <summary>
    /// Applies compression to a complete body when it is eligible: returns the bytes to send and the headers to use.
    /// Responses that could be compressed always get <c>Vary: Accept-Encoding</c>, so shared caches keep the variants apart.
    /// </summary>
    private byte[] NegotiateBody(byte[] body, string mimeType, int statusCode, ref Dictionary<string, string>? customHeaders)
    {
        var options = config.Compression;
        if (!options.Enabled || statusCode is < 200 or 204 or 206 or 304 || !options.IsCompressible(mimeType) ||
            body.Length < options.MinSizeBytes ||
            (customHeaders != null && (customHeaders.ContainsKey("Content-Encoding") || customHeaders.ContainsKey("Content-Range"))))
        {
            return body;
        }

        customHeaders = customHeaders != null
            ? new Dictionary<string, string>(customHeaders, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        customHeaders["Vary"] = customHeaders.TryGetValue("Vary", out var vary) && !vary.Contains("Accept-Encoding", StringComparison.OrdinalIgnoreCase)
            ? vary + ", Accept-Encoding"
            : "Accept-Encoding";

        var coding = SelectCoding(mimeType, body.Length);
        if (coding == ContentCoding.None)
        {
            return body;
        }

        var compressed = Compress(body, coding);
        if (compressed.Length >= body.Length)
        {
            return body; // incompressible content: not worth announcing a coding
        }

        customHeaders["Content-Encoding"] = CodingName(coding);
        return compressed;
    }
}
