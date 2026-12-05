// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using HSB.Constants;
using HSB.Utils;

namespace HSB;

// Sending files: validators (ETag, Last-Modified), conditional requests and byte ranges.
public partial class Response
{
    private enum RangeOutcome
    {
        None,
        Satisfiable,
        NotSatisfiable
    }

    /// <summary>
    /// Loads a file from a given path and sends an HTTP Response. For a plain GET/HEAD the response carries
    /// <c>ETag</c>, <c>Last-Modified</c> and <c>Accept-Ranges</c>, answers <c>If-None-Match</c>/<c>If-Modified-Since</c>
    /// with 304 and serves <c>Range</c> requests with 206 (or 416 when the range cannot be satisfied).
    /// </summary>
    /// <param name="absPath">Path (absolute) of the file</param>
    /// <param name="mimeType">MimeType of the file</param>
    /// <param name="statusCode">Response status code</param>
    /// <param name="customHeaders"></param>
    public void SendFile(string absPath, string? mimeType = null, int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var mime = mimeType ??
                   MimeTypeUtils.GetMimeType(Path.GetExtension(absPath)) ?? MimeTypeUtils.APPLICATION_OCTET;
        var info = new FileInfo(absPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException("File not found", absPath);
        }

        var headers = customHeaders != null
            ? new Dictionary<string, string>(customHeaders, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        long start = 0;
        var length = info.Length;
        var status = statusCode;

        var coding = ContentCoding.None;
        var plainGet = statusCode == HttpCodes.OK &&
                       request.Method is HSB.Constants.HttpMethod.Get or HSB.Constants.HttpMethod.Head;
        if (plainGet)
        {
            var lastModified = TruncateToSeconds(info.LastWriteTimeUtc);
            var etag = $"\"{info.Length:x}-{lastModified.Ticks:x}\"";
            headers["Last-Modified"] = FormatHttpDate(lastModified);
            headers["ETag"] = etag;
            headers["Accept-Ranges"] = "bytes";
            // Small text-like files can be compressed on the fly; the validator is per content coding, as RFC 9110 requires.
            var compression = config.Compression;
            if (compression.Enabled && info.Length >= compression.MinSizeBytes &&
                info.Length <= compression.MaxStaticFileBytes && compression.IsCompressible(mime) &&
                !request.Headers.ContainsKey("Range"))
            {
                headers["Vary"] = headers.TryGetValue("Vary", out var vary) &&
                                  !vary.Contains("Accept-Encoding", StringComparison.OrdinalIgnoreCase)
                    ? vary + ", Accept-Encoding"
                    : "Accept-Encoding";
                coding = SelectCoding(mime, info.Length);
                if (coding != ContentCoding.None)
                {
                    etag = etag[..^1] + "-" + CodingName(coding) + "\"";
                    headers["ETag"] = etag;
                }
            }

            if (!string.IsNullOrWhiteSpace(config.StaticCacheControl) && !headers.ContainsKey("Cache-Control"))
            {
                headers["Cache-Control"] = config.StaticCacheControl;
            }

            if (IsNotModified(etag, lastModified))
            {
                headers["Content-Type"] = mime;
                SendWithoutBody(HttpCodes.NOT_MODIFIED, headers);
                return;
            }

            switch (EvaluateRange(info.Length, etag, lastModified, out var first, out var last))
            {
                case RangeOutcome.NotSatisfiable:
                    headers["Content-Range"] = $"bytes */{info.Length}";
                    SendWithoutBody(HttpCodes.RANGE_NOT_SATISFIABLE, headers);
                    return;
                case RangeOutcome.Satisfiable:
                    status = HttpCodes.PARTIAL_CONTENT;
                    start = first;
                    length = last - first + 1;
                    headers["Content-Range"] = $"bytes {first}-{last}/{info.Length}";
                    break;
            }
        }

        if (coding != ContentCoding.None && status == HttpCodes.OK)
        {
            var compressed = Compress(File.ReadAllBytes(absPath), coding);
            if (compressed.Length < info.Length)
            {
                headers["Content-Encoding"] = CodingName(coding);
                var text = GetHeaders(status, compressed.Length, mime, headers);
                SendInternal(System.Text.Encoding.UTF8.GetBytes(text), disconnect: false, throwOnError: false);
                SendInternal(OmitBody ? ReadOnlyMemory<byte>.Empty : compressed, disconnect: true, throwOnError: false);
                return;
            }
        }

        using var stream = new FileStream(absPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
            FileOptions.SequentialScan);
        if (start > 0)
        {
            stream.Seek(start, SeekOrigin.Begin);
        }

        SendStream(stream, length, mime, status, headers);
    }

    private void SendWithoutBody(int statusCode, Dictionary<string, string> headers)
    {
        var text = GetHeaders(statusCode, 0, MimeTypeUtils.TEXT_PLAIN, headers);
        SendInternal(System.Text.Encoding.UTF8.GetBytes(text), disconnect: false, throwOnError: false);
        SendInternal(ReadOnlyMemory<byte>.Empty, disconnect: true, throwOnError: false);
    }

    /// <summary>RFC 9110 section 13.1.2 and 13.1.3: If-None-Match wins over If-Modified-Since.</summary>
    private bool IsNotModified(string etag, DateTime lastModifiedUtc)
    {
        if (request.Headers.TryGetValue("If-None-Match", out var ifNoneMatch))
        {
            return ifNoneMatch.Trim() == "*" ||
                   ifNoneMatch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                       .Select(tag => tag.StartsWith("W/", StringComparison.Ordinal) ? tag[2..] : tag)
                       .Contains(etag);
        }

        return request.Headers.TryGetValue("If-Modified-Since", out var ifModifiedSince) &&
               TryParseHttpDate(ifModifiedSince, out var since) &&
               lastModifiedUtc <= since;
    }

    /// <summary>
    /// Single byte ranges only: several ranges, other units and malformed headers are ignored (the whole file is
    /// sent), which RFC 9110 section 14.2 allows.
    /// </summary>
    private RangeOutcome EvaluateRange(long fileLength, string etag, DateTime lastModifiedUtc, out long first, out long last)
    {
        first = last = 0;
        if (fileLength == 0 ||
            !request.Headers.TryGetValue("Range", out var range) ||
            !range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            return RangeOutcome.None;
        }

        // If-Range: the range only applies when the client still has the current version.
        if (request.Headers.TryGetValue("If-Range", out var ifRange))
        {
            var current = ifRange.Trim() == etag ||
                          (TryParseHttpDate(ifRange, out var date) && date == lastModifiedUtc);
            if (!current)
            {
                return RangeOutcome.None;
            }
        }

        var spec = range[6..].Trim();
        var dash = spec.IndexOf('-');
        if (spec.Contains(',') || dash < 0)
        {
            return RangeOutcome.None;
        }

        var firstText = spec[..dash].Trim();
        var lastText = spec[(dash + 1)..].Trim();

        if (firstText.Length == 0)
        {
            // suffix range: the last N bytes
            if (!long.TryParse(lastText, NumberStyles.None, CultureInfo.InvariantCulture, out var suffix))
            {
                return RangeOutcome.None;
            }

            if (suffix == 0)
            {
                return RangeOutcome.NotSatisfiable;
            }

            first = Math.Max(0, fileLength - suffix);
            last = fileLength - 1;
            return RangeOutcome.Satisfiable;
        }

        if (!long.TryParse(firstText, NumberStyles.None, CultureInfo.InvariantCulture, out first))
        {
            return RangeOutcome.None;
        }

        if (lastText.Length == 0)
        {
            last = fileLength - 1;
        }
        else if (!long.TryParse(lastText, NumberStyles.None, CultureInfo.InvariantCulture, out last) || last < first)
        {
            return RangeOutcome.None; // syntactically invalid: ignore the header
        }

        if (first >= fileLength)
        {
            return RangeOutcome.NotSatisfiable;
        }

        last = Math.Min(last, fileLength - 1);
        return RangeOutcome.Satisfiable;
    }

    private static DateTime TruncateToSeconds(DateTime utc)
    {
        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private static string FormatHttpDate(DateTime utc)
    {
        return utc.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture);
    }

    private static bool TryParseHttpDate(string value, out DateTime utc)
    {
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            utc = parsed.UtcDateTime;
            return true;
        }

        utc = default;
        return false;
    }
}
