// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Globalization;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using HSB.Constants;
using HSB.Components;
using System.Net.Security;
using HSB.Utils;

namespace HSB;

// Convenience senders: redirects, status shortcuts, JSON, attributes, cookies and headers.
public partial class Response
{
    #region Redirect methods

    /// <summary>
    /// Sends a redirect to the client
    /// </summary>
    /// <param name="route"></param>
    /// <param name="statusCode"></param>
    public void Redirect(string route, int statusCode = HttpCodes.FOUND)
    {
        HeaderSafety.EnsureSafe("Location", route);
        if (statusCode < 300 || statusCode > 399)
            throw new ArgumentOutOfRangeException(nameof(statusCode), statusCode, "A redirect needs a 3xx status code");

        var response = GetHeaders(
            statusCode,
            0,
            MimeTypeUtils.TEXT_PLAIN,
            new Dictionary<string, string>() {{"Location", route}}
        );

        SendInternal(Encoding.UTF8.GetBytes(response), disconnect: true, throwOnError: false);
    }

    #endregion
    #region Json sending related methods

    private static readonly JsonSerializerOptions DefaultJsonOptions = new() {IncludeFields = true, WriteIndented = true};

    /// <summary>Serializes a value and sends it as <c>application/json</c>.</summary>
    /// <param name="value">The value; its runtime type decides what is written</param>
    /// <param name="statusCode">Status code of the response</param>
    /// <param name="options">Serializer options; by default fields are included and the output is indented</param>
    public void Json(object? value, int statusCode = HttpCodes.OK, JsonSerializerOptions? options = null) =>
        JsonText(JsonSerializer.Serialize(value, options ?? DefaultJsonOptions), statusCode);

    /// <summary>Sends text that already is JSON as <c>application/json</c>.</summary>
    public void JsonText(string json, int statusCode = HttpCodes.OK) => Send(json, "application/json", statusCode);

    /// <summary>
    /// Not callable: until 0.5 a string was sent as it was, now <see cref="Json(object?,int,JsonSerializerOptions?)"/>
    /// would encode it again. The error keeps old code from changing meaning without notice.
    /// </summary>
    [Obsolete("Use JsonText to send a string that already is JSON, or Json((object) text) to encode the string.", true)]
    public void Json(string json, int statusCode = HttpCodes.OK) => JsonText(json, statusCode);

    #endregion
    #region attributes methods

    //function related to a basic preprocessing feature

    /// <summary>
    /// Adds an attribute to the HTML file that will be processed, if it already exists it will be overwritten
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    /// <param name="value">Value of the attribute</param>
    public void AddAttribute(string name, string value)
    {
        attributes[name] = value;
    }

    /// <summary>
    /// Removes an attribute to the HTML file that will be processed
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    public void RemoveAttribute(string name)
    {
        attributes.Remove(name);
    }

    /// <summary>
    /// Retrieves the value of an attribute to the HTML file that will be processed, if it doesn't exist it will return an empty string
    /// </summary>
    /// <param name="name">Name of the attribute</param>
    public string GetAttribute(string name)
    {
        return attributes.GetValueOrDefault(name, string.Empty);
    }

    /// <summary>
    /// Adds a Set-Cookie header to the current response.
    /// Thread-safe because cookies are snapshotted during header generation.
    /// </summary>
    /// <param name="cookie"></param>
    public void AddCookie(string cookie)
    {
        HeaderSafety.EnsureSafe("Set-Cookie", cookie);
        lock (responseCookies)
        {
            responseCookies.Add(cookie);
        }
    }

    /// <summary>Replaces the cookies of this name added so far with the given one, or just removes them.</summary>
    internal void ReplaceCookie(string name, string? cookie)
    {
        lock (responseCookies)
        {
            responseCookies.RemoveAll(c => c.StartsWith(name + "=", StringComparison.Ordinal));
            if (cookie != null)
            {
                responseCookies.Add(cookie);
            }
        }
    }

    public void SetHeader(string name, string value)
    {
        HeaderSafety.EnsureSafe(name, value);
        lock (responseHeaders)
        {
            responseHeaders[name] = value;
        }
    }

    public void RemoveHeader(string name)
    {
        lock (responseHeaders)
        {
            responseHeaders.Remove(name);
        }
    }

    public bool TryGetHeader(string name, out string value)
    {
        lock (responseHeaders)
        {
            return responseHeaders.TryGetValue(name, out value!);
        }
    }

    #endregion
}
