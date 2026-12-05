// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Constants.TLS;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HSB.Routing;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Request middleware pipeline: security headers and rate limiting.
public partial class Server
{
    private void RebuildRequestPipeline()
    {
        _requestPipeline = BuildRequestPipeline();
    }

    private RequestPipelineDelegate BuildRequestPipeline()
    {
        RequestPipelineDelegate pipeline = ProcessRequestCoreAsync;

        if (_config.Security.Headers.Enabled)
        {
            pipeline = WrapMiddleware(ApplySecurityHeadersAsync, pipeline);
        }

        if (Http3Requested)
        {
            pipeline = WrapMiddleware(AdvertiseHttp3Async, pipeline);
        }

        if (_requestRateLimiter != null)
        {
            pipeline = WrapMiddleware(ApplyRateLimitAsync, pipeline);
        }

        for (var i = _config.Middleware.Count - 1; i >= 0; i--)
        {
            pipeline = WrapMiddleware(_config.Middleware[i], pipeline);
        }

        // outermost: a refused address reaches nothing else
        pipeline = WrapMiddleware(ApplyIpFilterAsync, pipeline);

        return pipeline;
    }

    private static RequestPipelineDelegate WrapMiddleware(RequestMiddleware middleware, RequestPipelineDelegate next)
    {
        return context => middleware(context, () => next(context));
    }

    private ValueTask ApplySecurityHeadersAsync(RequestContext context, MiddlewareNext next)
    {
        var headers = _config.Security.Headers;
        if (!headers.Enabled)
        {
            return next();
        }

        if (headers.AddContentTypeOptionsHeader)
        {
            context.Response.SetHeader("X-Content-Type-Options", "nosniff");
        }

        if (headers.AddFrameOptionsHeader)
        {
            context.Response.SetHeader("X-Frame-Options", headers.FrameOptionsValue);
        }

        if (headers.AddReferrerPolicyHeader)
        {
            context.Response.SetHeader("Referrer-Policy", headers.ReferrerPolicyValue);
        }

        if (headers.AddPermissionsPolicyHeader)
        {
            context.Response.SetHeader("Permissions-Policy", headers.PermissionsPolicyValue);
        }

        if (headers.AddCrossOriginOpenerPolicyHeader)
        {
            context.Response.SetHeader("Cross-Origin-Opener-Policy", headers.CrossOriginOpenerPolicyValue);
        }

        if (headers.AddCrossOriginResourcePolicyHeader)
        {
            context.Response.SetHeader("Cross-Origin-Resource-Policy", headers.CrossOriginResourcePolicyValue);
        }

        if (headers.AddStrictTransportSecurityHeader && context.Request.IsTls)
        {
            context.Response.SetHeader("Strict-Transport-Security", headers.StrictTransportSecurityValue);
        }

        foreach (var header in headers.CustomHeaders)
        {
            context.Response.SetHeader(header.Key, header.Value);
        }

        return next();
    }

    private ValueTask ApplyRateLimitAsync(RequestContext context, MiddlewareNext next)
    {
        if (_requestRateLimiter == null)
        {
            return next();
        }

        if (!_config.Security.RateLimit.ApplyToWebSocketHandshake && context.Request.IsWebSocket())
        {
            return next();
        }

        var decision = _requestRateLimiter.Evaluate(context.Request.ClientIp);
        if (decision.Limit > 0 && _config.Security.RateLimit.AddResponseHeaders)
        {
            context.Response.SetHeader("X-RateLimit-Limit", decision.Limit.ToString());
            context.Response.SetHeader("X-RateLimit-Remaining", decision.Remaining.ToString());
            context.Response.SetHeader("X-RateLimit-Reset", decision.RetryAfterSeconds.ToString());
        }

        if (decision.Allowed)
        {
            return next();
        }

        if (decision.RetryAfterSeconds > 0)
        {
            context.Response.SetHeader("Retry-After", decision.RetryAfterSeconds.ToString());
        }

        _config.Log.Warning(
            $"Rate limit exceeded ip={context.Request.ClientIp} path={context.Request.Path}");
        new Error(context.Response, _config, "Rate limit exceeded", HttpCodes.TOO_MANY_REQUESTS).Throw();
        return ValueTask.CompletedTask;
    }
}
