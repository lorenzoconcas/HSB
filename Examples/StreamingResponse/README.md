# StreamingResponse

A pretend assistant that writes its answer a piece at a time, as chat services do.

```bash
dotnet run          # open http://localhost:8080
curl -N -H 'Content-Type: application/json' -d '{"question":"hello"}' http://localhost:8080/streaming_service
```

The handler opens the stream, adds the pieces and closes it:

```csharp
await res.InitStream();
foreach (var chunk in chunks)
{
    await res.AddStreamChunk(chunk + "\n\n");
    await Task.Delay(1300);
}
await res.EndStream();
```

On the other side the page reads `response.body` as it arrives. The answers are fixed texts chosen by looking for a
few words in the question (`weather`, `who are you`, `hello`). The page calls `http://localhost:8080`, so change that
address too if you change the port.
