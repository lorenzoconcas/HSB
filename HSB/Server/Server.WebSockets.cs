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
using HSB.Components.Attributes;
using HSB.Components.Controller;
using HSB.Constants.TLS.Manual;
using HSB.Exceptions;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Per-IP WebSocket connection slots.
public partial class Server
{
    private bool TryReserveWebSocketConnectionSlot(string remoteIp, int maxConnectionsPerIp)
    {
        while (true)
        {
            if (_webSocketConnectionsByIp.TryGetValue(remoteIp, out var current))
            {
                if (current >= maxConnectionsPerIp)
                {
                    return false;
                }

                if (_webSocketConnectionsByIp.TryUpdate(remoteIp, current + 1, current))
                {
                    return true;
                }

                continue;
            }

            if (_webSocketConnectionsByIp.TryAdd(remoteIp, 1))
            {
                return true;
            }
        }
    }

    private void ReleaseWebSocketConnectionSlot(string remoteIp)
    {
        while (_webSocketConnectionsByIp.TryGetValue(remoteIp, out var current))
        {
            if (current <= 1)
            {
                if (_webSocketConnectionsByIp.TryRemove(remoteIp, out _))
                {
                    return;
                }

                continue;
            }

            if (_webSocketConnectionsByIp.TryUpdate(remoteIp, current - 1, current))
            {
                return;
            }
        }
    }
}
