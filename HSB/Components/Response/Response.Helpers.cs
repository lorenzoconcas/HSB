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
    #region Staus codes shorthand methods

    //common status codes
    /// <summary>
    /// Bad Request
    /// </summary>
    public void E400()
    {
        SendCode(HttpCodes.BAD_REQUEST);
    }

    /// <summary>
    /// Unauthorized
    /// </summary>
    public void E401()
    {
        SendCode(HttpCodes.UNAUTHORIZED);
    }

    /// <summary>
    /// Not Found
    /// </summary>
    public void E404()
    {
        SendCode(HttpCodes.NOT_FOUND);
    }

    /// <summary>
    /// Internal Server Error
    /// </summary>
    public void E500()
    {
        SendCode(HttpCodes.INTERNAL_SERVER_ERROR);
    }

    #endregion
    #region Json sending related methods

    /// <summary>
    /// Sends an HTTP Response with a JSON body passed as parameter
    /// </summary>
    /// <param name="content">String of the body in JSON format</param>
    /// <param name="statusCode">Set a custom status code if provided</param>
    public void Json(string content, int statusCode = HttpCodes.OK)
    {
        Send(content, "application/json", statusCode);
    }

    /// <summary>
    /// Serializes and sends an Object in JSON format
    /// </summary>
    /// <param name="o">Object to be serialized and sent as response</param>
    /// <param name="options">Options for the serializer (System.Text.Json.JsonSerializer)</param>
    /// <param name="statusCode">Status code of response</param>
    public void Json<T>(T o, JsonSerializerOptions options, int statusCode = HttpCodes.OK)
    {
        Json(JsonSerializer.Serialize(o, options), statusCode);
    }

    /// <summary>
    /// Serialize and sends an Object in JSON Format
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="o"></param>
    /// <param name="includeFields">Whether include fields of the object</param>
    /// <param name="writeIndented"></param>
    /// <param name="statusCode">Status code of response</param>
    public void Json<T>(T o, int statusCode = HttpCodes.OK, bool includeFields = true, bool writeIndented = true)
    {
        JsonSerializerOptions jo = new()
        {
            IncludeFields = includeFields,
            MaxDepth = 0,
            WriteIndented = writeIndented
        };

        Json(JsonSerializer.Serialize(o, jo), statusCode);
    }


    /// <summary>
    /// Alternate name for function JSON
    /// </summary>
    /// <typeparam name="T">Type fo the object to be serialized</typeparam>
    /// <param name="o">Object that will be serialized</param>
    /// <param name="includeFields">If include all private fields</param>
    /// <param name="writeIndented">Set true to indent JSON output</param>
    /// <param name="statusCode">Status code of response</param>
    public void SendJson<T>(T o, int statusCode = HttpCodes.OK, bool includeFields = true, bool writeIndented = true) =>
        Json(o, statusCode, includeFields, writeIndented);

    ///<summary>
    /// Alternate name for function JSON
    /// </summary>
    /// <param name="content"></param>                
    public void SendJson(string content) => Json(content, HttpCodes.OK);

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
