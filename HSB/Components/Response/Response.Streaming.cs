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
using HSB.Exceptions;
using System.Net.Security;
using HSB.Constants.TLS.Manual;
using HSB.Utils;

namespace HSB;

// Chunked streaming responses.
public partial class Response
{
    #region Streaming Response Methods

    // Streaming Response methods
    /// <summary>
    /// Inizializza una risposta HTTP in modalità chunked streaming.
    /// Invia gli header HTTP con Transfer-Encoding: chunked.
    /// Deve essere chiamata prima di AddStreamChunk/EndStream.
    /// </summary>
    public async Task InitStream(string mimeType = "text/plain", int statusCode = HttpCodes.OK,
        Dictionary<string, string>? customHeaders = null)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"Transfer-Encoding", "chunked"},
            {"Content-Type", mimeType},
            {"Connection", EffectiveKeepAlive ? "keep-alive" : "close"}
        };

        if (customHeaders != null)
        {
            foreach (var h in customHeaders)
                headers[h.Key] = h.Value;
        }

        string headerStr = GetHeaders(statusCode, 0, mimeType, headers);
        await WriteRaw(Encoding.UTF8.GetBytes(headerStr));
    }

    /// <summary>
    /// Invia un blocco (chunk) di dati al client secondo la codifica HTTP chunked.
    /// Può essere chiamata più volte dopo InitStream per inviare contenuti progressivi.
    /// </summary>
    public async Task AddStreamChunk(string data)
    {
        byte[] chunkBytes = Encoding.UTF8.GetBytes(data);
        byte[] sizeBytes = Encoding.ASCII.GetBytes($"{chunkBytes.Length:X}\r\n");
        if (OmitBody)
        {
            return; // HEAD: the headers already told the client everything
        }

        await WriteRaw(sizeBytes);
        await WriteRaw(chunkBytes);
        await WriteRaw("\r\n"u8.ToArray());
    }

    /// <summary>
    /// Termina una risposta HTTP in streaming inviando il chunk finale.
    /// Obbligatorio per chiudere correttamente la connessione secondo lo standard.
    /// </summary>
    public async Task EndStream()
    {
        if (streamClosed || responseCompleted)
            return;

        if (!OmitBody)
        {
            await WriteRaw(Encoding.UTF8.GetBytes("0\r\n\r\n"));
        }
        // A write error inside WriteRaw sets streamClosed itself; only a clean terminating chunk completes the response.
        if (!streamClosed && EffectiveKeepAlive)
        {
            responseCompleted = true;
            return;
        }

        streamClosed = true;
    }

    /// <summary>
    /// Scrive direttamente byte sulla connessione attiva (SSL o socket).
    /// Utilizzato internamente da InitStream/AddStreamChunk/EndStream.
    /// </summary>
    private async Task WriteRaw(ReadOnlyMemory<byte> data)
    {
        if (streamClosed || responseCompleted)
            return;
        try
        {
            if (_tlsHandler != null)
            {
                if (MemoryMarshal.TryGetArray(data, out var segment) && segment.Array != null)
                {
                    _tlsHandler.Write(segment.Array, segment.Offset, segment.Count);
                }
                else
                {
                    var bytes = data.ToArray();
                    _tlsHandler.Write(bytes, 0, bytes.Length);
                }

                return;
            }

            if (sslStream != null)
            {
                await sslStream.WriteAsync(data);
                await sslStream.FlushAsync();
            }
            else
            {
                int sent = 0;

                while (sent < data.Length)
                {
                    sent += await socket.SendAsync(
                        data[sent..],
                        SocketFlags.None
                    );
                }
            }
        }
        catch (SocketException ex) when (
            ex.SocketErrorCode == SocketError.ConnectionReset ||
            ex.SocketErrorCode == SocketError.Shutdown ||
            ex.SocketErrorCode == SocketError.ConnectionAborted)
        {
            streamClosed = true;
        }
        catch (IOException)
        {
            streamClosed = true;
        }
        catch (ObjectDisposedException)
        {
            streamClosed = true;
        }
        catch (Exception e)
        {
            streamClosed = true;
            config.Debug.WARNING("Errore durante WriteRaw: " + e.Message);
        }
    }

    #endregion
}
