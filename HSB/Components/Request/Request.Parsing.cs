using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB.Components;
using HSB.Constants;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

// Request parsing: request line, query string, headers, cookies, authentication data and body.
public partial class Request
{
    private void ParseRequest()
    {
        if (string.IsNullOrWhiteSpace(reqText))
        {
            //empty request
            Url = "/";
            Protocol = HttpProtocol.HTTP1_0;
            Method = HttpMethod.Get;
            body = "";
            rawBody = [];
            session = new Session(); //default, invalid session
            Terminal.Info("Got an empty request, setting default values");
            return;
        }

        try
        {
            if (requestContent.Count == 0 || string.IsNullOrWhiteSpace(requestContent[0]))
            {
                MarkInvalidRequest("Missing request line");
                return;
            }

            string[] firstLine = requestContent[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (firstLine.Length != 3)
            {
                MarkInvalidRequest($"Malformed request line: {requestContent[0]}");
                return;
            }

            Method = HttpUtils.GetMethod(firstLine[0]);

            if (Method == HttpMethod.Unknown)
            {
                MarkInvalidRequest($"Unsupported HTTP method: {firstLine[0]}");
                return;
            }

            string rawTarget = firstLine[1];
            this.rawTarget = rawTarget;

            if (string.IsNullOrWhiteSpace(rawTarget))
            {
                MarkInvalidRequest("Missing request target");
                return;
            }

            string[] targetParts = rawTarget.Split('?', 2);
            Url = targetParts[0];
            queryString = targetParts.Length == 2 ? targetParts[1] : string.Empty;

            if (string.IsNullOrWhiteSpace(Url))
            {
                Url = "/";
            }

            if (!Url.StartsWith('/') && Url.EndsWith('/'))
            {
                //delete last "/" if url is like "example.com/"
                Url = Url[..^1];
            }

            Protocol = HttpUtils.GetProtocol(firstLine[2]);

            if (queryString.Length != 0)
            {
                ParseQueryString(queryString);
            }

            ParseHeaders();
            if (Method == HttpMethod.Query &&
                (!headers.TryGetValue("Content-Type", out var queryContentType) ||
                 string.IsNullOrWhiteSpace(queryContentType) ||
                 !System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(queryContentType, out _)))
            {
                MarkInvalidRequest("QUERY requests require a valid Content-Type header", HttpCodes.BAD_REQUEST);
                return;
            }

            ExtractAuthData();
            TryExtractAndSetOAuth1_0();

            //oAuth2.0 token 
            if (parameters.TryGetValue("access_token", out string? tkn))
            {
                oAuth20Token = tkn;
            }

            ParseCookies();
            ValidateSecurityRules();
            if (!IsValidRequest)
            {
                return;
            }
            AttachBodyData();

            if (StreamedBody == null && IsFileUpload() && headers.TryGetValue("Content-Type", out string? contentType))
            {
                string[] contentTypeParts = contentType.Split("boundary=", 2, StringSplitOptions.None);

                if (contentTypeParts.Length == 2 && !string.IsNullOrWhiteSpace(contentTypeParts[1]))
                {
                    multiPartFormData ??= rawBodyFilePath != null
                        ? new MultiPartFormData(rawBodyFilePath, contentTypeParts[1], config.Upload, config.Http)
                        : new MultiPartFormData(rawBody, contentTypeParts[1], config.Upload, config.Http);
                }
                else
                {
                    MarkInvalidRequest("Missing multipart boundary", HttpCodes.BAD_REQUEST);
                    return;
                }
            }

            if (StreamedBody == null && IsFormUpload())
            {
                form = new Form(body);
            }

            ValidRequest = true;
        }
        catch (MultipartParseException e)
        {
            MarkInvalidRequest(e.Message, e.StatusCode);
        }
        catch (Exception e)
        {
            MarkInvalidRequest(e.Message);
        }
    }

    private void MarkInvalidRequest(string reason, int statusCode = HttpCodes.BAD_REQUEST)
    {
        config.Debug.WARNING($"Invalid request: {reason}");
        ValidRequest = false;
        IsValidRequest = false;
        InvalidStatusCode = statusCode;
        InvalidReason = string.IsNullOrWhiteSpace(reason) ? "Invalid Request" : reason;
    }

    private void ParseQueryString(string queryString)
    {
        if (string.IsNullOrWhiteSpace(queryString))
        {
            return;
        }

        if (config.Security.Validation.Enabled &&
            config.Security.Validation.MaxQueryStringLength > 0 &&
            queryString.Length > config.Security.Validation.MaxQueryStringLength)
        {
            MarkInvalidRequest("Query string too long", HttpCodes.URI_TOO_LONG);
            return;
        }

        string[] requestParameters = queryString.Split('&', StringSplitOptions.RemoveEmptyEntries);
        if (config.Security.Validation.Enabled &&
            requestParameters.Length > config.Security.Validation.MaxQueryParameterCount)
        {
            MarkInvalidRequest("Too many query parameters", HttpCodes.BAD_REQUEST);
            return;
        }

        foreach (var p in requestParameters)
        {
            if (p.Length > 2048)
            {
                continue;
            }
            string[] pair = p.Split('=', 2);
            string key = SafeUrlDecode(pair[0]);
            string value = pair.Length == 2 ? SafeUrlDecode(pair[1]) : string.Empty;

            if (!string.IsNullOrWhiteSpace(key))
            {
                parameters[key] = value;
            }
        }
    }

    private void ParseHeaders()
    {
        for (int i = 1; i < requestContent.Count; i++)
        {
            string r = requestContent[i];

            if (r == "")
            {
                break;
            }

            if (r.Length > 4096)
            {
                continue;
            }
            rawHeaders.Add(r);

            int separatorIndex = r.IndexOf(':');

            if (separatorIndex <= 0)
            {
                throw new InvalidDataException($"Malformed header: {r}");
            }

            string key = r[..separatorIndex].Trim();
            string value = r[(separatorIndex + 1)..].Trim();

            if (string.IsNullOrWhiteSpace(key) || !IsValidHeaderName(key))
            {
                throw new InvalidDataException($"Invalid header name: {key}");
            }

            if (value.Contains('\r') || value.Contains('\n') || value.Contains('\0'))
            {
                throw new InvalidDataException($"Invalid header value for {key}");
            }

            if (!headers.TryAdd(key, value))
            {
                if (NonRepeatableHeaders.Contains(key))
                {
                    throw new InvalidDataException($"Duplicate header not allowed: {key}");
                }

                headers[key] = CombineHeaderValues(key, headers[key], value);
            }
        }
    }

    private void ExtractAuthData()
    {
        if (!headers.TryGetValue("Authorization", out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (value.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            string base64Credentials = value[6..].Trim();

            try
            {
                string decodedCredentials = Encoding.UTF8.GetString(Convert.FromBase64String(base64Credentials));
                string[] credentials = decodedCredentials.Split(':', 2);

                if (credentials.Length == 2)
                {
                    basicAuth = new Tuple<string, string>(credentials[0], credentials[1]);
                }
            }
            catch
            {
                // Invalid basic auth payload. Ignore it and keep request parsing alive.
            }

            return;
        }

        if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            oAuth20Token = value[7..].Trim();
        }
    }

    private void ParseCookies()
    {
        if (!headers.TryGetValue("Cookie", out string? val) || string.IsNullOrWhiteSpace(val))
        {
            return;
        }

        var cookieValues = val.Split(';', StringSplitOptions.RemoveEmptyEntries);

        var validationOptions = config.Security.Validation;
        if (validationOptions.Enabled && cookieValues.Length > validationOptions.MaxCookieCount)
        {
            MarkInvalidRequest("Too many cookies", HttpCodes.BAD_REQUEST);
            return;
        }

        foreach (var rawCookie in cookieValues)
        {
            var maxCookieLength = validationOptions.Enabled
                ? validationOptions.MaxCookieLengthBytes
                : 4096;
            if (rawCookie.Length > maxCookieLength)
            {
                continue;
            }
            string cookieText = rawCookie.Trim();

            if (string.IsNullOrWhiteSpace(cookieText) || !cookieText.Contains('='))
            {
                continue;
            }

            string[] pair = cookieText.Split('=', 2);
            string cookieName = pair[0].Trim();

            if (string.IsNullOrWhiteSpace(cookieName))
            {
                continue;
            }

            try
            {
                cookies[cookieName] = new Cookie(cookieText);
            }
            catch
            {
                // Invalid cookie format. Ignore single malformed cookie.
            }
        }
    }

    private void AttachBodyData()
    {
        if (rawBodyFilePath != null)
        {
            rawBody = [];
            body = string.Empty;
            return;
        }

        if (rawBody.Length == 0)
        {
            body = string.Empty;
            return;
        }

        body = Encoding.UTF8.GetString(rawBody);
    }

    private void TryExtractAndSetOAuth1_0()
    {
        OAuth10Information data = new(parameters);
        if (data.IsValid())
            oAuth10Information = data;

    }

    private static bool IsValidHeaderName(string key)
    {
        foreach (var ch in key)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        return true;
    }

    private static string CombineHeaderValues(string key, string currentValue, string newValue)
    {
        var separator = key.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ? "; " : ", ";
        return string.Concat(currentValue, separator, newValue);
    }
}
