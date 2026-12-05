// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Utils;

namespace HSB.Components.WebSockets;

public sealed class WebSocketOptions
{
    /// <summary>Size of the buffer used to read from a WebSocket connection, in bytes.</summary>
    public int ReceiveChunkSize { get; set; } = Configuration.KILOBYTE * 4;
    /// <summary>How often an idle connection wakes up to check for timeouts and send heartbeats, in milliseconds.</summary>
    public int ReceivePollTimeoutMilliseconds { get; set; } = 5000;
    /// <summary>A connection that sends nothing for this long is closed, in milliseconds.</summary>
    public int IdleTimeoutMilliseconds { get; set; } = 60000;
    /// <summary>After this much silence the server sends a ping, in milliseconds.</summary>
    public int HeartbeatIntervalMilliseconds { get; set; } = 15000;
    /// <summary>Largest single frame accepted; larger closes the connection with 1009.</summary>
    public int MaxFramePayloadBytes { get; set; } = Configuration.KILOBYTE * 64;
    /// <summary>Largest message (after reassembling fragments) accepted; larger closes with 1009.</summary>
    public int MaxMessagePayloadBytes { get; set; } = Configuration.KILOBYTE * 256;
    /// <summary>Largest number of connections on one endpoint; more get 429.</summary>
    public int MaxConnectionsPerEndpoint { get; set; } = 1000;
    /// <summary>Largest number of WebSocket connections in the server; more get 503.</summary>
    public int MaxConnectionsTotal { get; set; } = 10000;
    /// <summary>Largest number of connections from one IP; 0 means unlimited.</summary>
    public int MaxConnectionsPerIp { get; set; }
    /// <summary>Also check the handshake Origin against Configuration.Cors when one is set.</summary>
    public bool ValidateOriginWithCors { get; set; } = true;
    /// <summary>Refuse handshakes without an Origin header (this excludes non-browser clients).</summary>
    public bool RequireOriginHeader { get; set; }

    /// <summary>
    /// Accept browser handshakes from any Origin when no <see cref="AllowedOrigins"/> list and no global CORS policy
    /// is configured. Off by default: without it only same-origin browser handshakes (Origin host == Host header)
    /// are accepted, which blocks cross-site WebSocket hijacking of cookie-authenticated sockets.
    /// Clients that send no Origin header (non-browser clients) are never affected.
    /// </summary>
    public bool AllowAnyOrigin { get; set; }

    /// <summary>Data frames (text/binary/continuation) accepted per second on one connection; 0 disables the limit.</summary>
    public int MaxMessagesPerSecond { get; set; } = 200;

    /// <summary>Control frames (ping/pong/close) accepted per second on one connection; 0 disables the limit.</summary>
    public int MaxControlFramesPerSecond { get; set; } = 20;
    /// <summary>Refuse handshakes that do not offer a subprotocol from AllowedSubProtocols.</summary>
    public bool RequireKnownSubProtocol { get; set; }
    /// <summary>Do not log errors caused by clients that simply went away.</summary>
    public bool SuppressExpectedDisconnectErrors { get; set; } = true;
    /// <summary>Origins accepted for browser handshakes ("*" for any).</summary>
    public string[] AllowedOrigins { get; set; } = [];
    /// <summary>Subprotocols the server is willing to speak; the first one the client offers is selected.</summary>
    public string[] AllowedSubProtocols { get; set; } = [];

    internal static WebSocketOptions FromJson(JsonElement json)
    {
        var options = new WebSocketOptions();

        if (JsonUtils.Find(json, nameof(ReceiveChunkSize), out var receiveChunkSize))
        {
            options.ReceiveChunkSize = receiveChunkSize.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(ReceivePollTimeoutMilliseconds), out var receivePollTimeoutMilliseconds))
        {
            options.ReceivePollTimeoutMilliseconds = receivePollTimeoutMilliseconds.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(IdleTimeoutMilliseconds), out var idleTimeoutMilliseconds))
        {
            options.IdleTimeoutMilliseconds = idleTimeoutMilliseconds.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(HeartbeatIntervalMilliseconds), out var heartbeatIntervalMilliseconds))
        {
            options.HeartbeatIntervalMilliseconds = heartbeatIntervalMilliseconds.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxFramePayloadBytes), out var maxFramePayloadBytes))
        {
            options.MaxFramePayloadBytes = maxFramePayloadBytes.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxMessagePayloadBytes), out var maxMessagePayloadBytes))
        {
            options.MaxMessagePayloadBytes = maxMessagePayloadBytes.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxConnectionsPerEndpoint), out var maxConnectionsPerEndpoint))
        {
            options.MaxConnectionsPerEndpoint = maxConnectionsPerEndpoint.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxConnectionsTotal), out var maxConnectionsTotal))
        {
            options.MaxConnectionsTotal = maxConnectionsTotal.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxConnectionsPerIp), out var maxConnectionsPerIp))
        {
            options.MaxConnectionsPerIp = maxConnectionsPerIp.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(ValidateOriginWithCors), out var validateOriginWithCors))
        {
            options.ValidateOriginWithCors = validateOriginWithCors.GetBoolean();
        }

        if (JsonUtils.Find(json, nameof(RequireOriginHeader), out var requireOriginHeader))
        {
            options.RequireOriginHeader = requireOriginHeader.GetBoolean();
        }

        if (JsonUtils.Find(json, nameof(AllowAnyOrigin), out var allowAnyOrigin))
        {
            options.AllowAnyOrigin = allowAnyOrigin.GetBoolean();
        }

        if (JsonUtils.Find(json, nameof(MaxMessagesPerSecond), out var maxMessagesPerSecond))
        {
            options.MaxMessagesPerSecond = maxMessagesPerSecond.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(MaxControlFramesPerSecond), out var maxControlFramesPerSecond))
        {
            options.MaxControlFramesPerSecond = maxControlFramesPerSecond.GetInt32();
        }

        if (JsonUtils.Find(json, nameof(RequireKnownSubProtocol), out var requireKnownSubProtocol))
        {
            options.RequireKnownSubProtocol = requireKnownSubProtocol.GetBoolean();
        }

        if (JsonUtils.Find(json, nameof(SuppressExpectedDisconnectErrors), out var suppressExpectedDisconnectErrors))
        {
            options.SuppressExpectedDisconnectErrors = suppressExpectedDisconnectErrors.GetBoolean();
        }

        if (JsonUtils.Find(json, nameof(AllowedOrigins), out var allowedOrigins) &&
            allowedOrigins.ValueKind == JsonValueKind.Array)
        {
            options.AllowedOrigins = allowedOrigins.EnumerateArray()
                .Select(item => item.GetString())
                .OfType<string>()
                .ToArray();
        }

        if (JsonUtils.Find(json, nameof(AllowedSubProtocols), out var allowedSubProtocols) &&
            allowedSubProtocols.ValueKind == JsonValueKind.Array)
        {
            options.AllowedSubProtocols = allowedSubProtocols.EnumerateArray()
                .Select(item => item.GetString())
                .OfType<string>()
                .ToArray();
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        ReceiveChunkSize = Math.Max(256, ReceiveChunkSize);
        ReceivePollTimeoutMilliseconds = Math.Max(250, ReceivePollTimeoutMilliseconds);
        IdleTimeoutMilliseconds = Math.Max(ReceivePollTimeoutMilliseconds, IdleTimeoutMilliseconds);
        HeartbeatIntervalMilliseconds = Math.Max(1000, Math.Min(HeartbeatIntervalMilliseconds, IdleTimeoutMilliseconds));
        MaxFramePayloadBytes = Math.Max(125, MaxFramePayloadBytes);
        MaxMessagePayloadBytes = Math.Max(MaxFramePayloadBytes, MaxMessagePayloadBytes);
        MaxConnectionsPerEndpoint = Math.Max(1, MaxConnectionsPerEndpoint);
        MaxConnectionsTotal = Math.Max(MaxConnectionsPerEndpoint, MaxConnectionsTotal);
        MaxConnectionsPerIp = Math.Max(0, MaxConnectionsPerIp);
        MaxMessagesPerSecond = Math.Max(0, MaxMessagesPerSecond);
        MaxControlFramesPerSecond = Math.Max(0, MaxControlFramesPerSecond);
        AllowedOrigins = AllowedOrigins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        AllowedSubProtocols = AllowedSubProtocols
            .Where(protocol => !string.IsNullOrWhiteSpace(protocol))
            .Select(protocol => protocol.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
