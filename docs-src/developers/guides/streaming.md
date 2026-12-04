---
title: Streaming responses
section: Guides
order: 80
description: Chunked responses for logs, progress and NDJSON feeds.
---

# Streaming responses

A streamed response sends its body in pieces while the handler is still running. HSB uses chunked transfer encoding, so the client can
read each piece as it arrives.

@sample streaming-ndjson

1. `InitStream(contentType)` sends the status line and headers.
2. `AddStreamChunk(text)` sends one piece, as often as you like.
3. `EndStream()` sends the terminating chunk. **Always call it**: without it the client waits for more data, and the connection cannot be reused.

`application/x-ndjson` (one JSON object per line) is an easy format to consume from `fetch` with a stream reader, and good for logs,
progress reports and long-running jobs. Use it with a normal `GET`:

```bash
curl -N http://localhost:8080/events
```

## Details

* If the client disconnects, later `AddStreamChunk` calls are ignored quietly: check nothing, just finish your loop.
* A streamed body is **not compressed** and does not support ranges.
* A `HEAD` request to a streaming route receives the headers only.
* Behind a reverse proxy, turn response buffering off for the route (`proxy_buffering off;` in nginx) or the pieces arrive all at once.
* For a notification channel that also needs messages **from** the client, use a [WebSocket](websockets.md).

## Example: reporting progress

@styles progress
