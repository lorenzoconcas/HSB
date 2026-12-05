---
title: Versioni e aggiornamento
section: Reference
order: 30
description: Cosa è cambiato tra le release, e cosa controllare quando aggiorni.
---

# Versioni e aggiornamento {#versions-and-upgrading}

La storia completa è nelle [novità](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS_ita.md) (l'[originale in
inglese](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS.md) sta accanto). HSB è pre-1.0: leggi le «Breaking changes» di ogni versione che attraversi.

## Passare dalla 1.0.0-beta.1 o dalla 0.5 {#coming-from-1-0-0-beta-1}

| Cambiamento | Cosa fare |
|---|---|
| OpenAPI è **spento** di default | Per mantenere `/openapi.json` e `/api`, imposta `config.OpenApi.Mode = Mode.SwaggerOnly` (o `Full`, che scrive anche il file) |
| I token Bearer **scadono dopo 24 ore** | Per i token registrati una volta all'avvio passa `lifetime: Timeout.InfiniteTimeSpan` o imposta `config.Credentials.BearerTokenLifetime` ([Durata dei token](../guides/authentication.md#token-lifetime)) |
| Le risposte hanno un proprio timeout di scrittura | Le scritture seguono `Http.WriteTimeoutSeconds` (30 s) invece di `Http.KeepAliveTimeoutSeconds`, e ora vale anche per streaming, HTTP/2 e HTTP/3 |

## Passare dalla 0.5.4 {#coming-from-0-5-4}

`Start` e `StartAsync` non hanno più il parametro `openInBrowser`, che non funzionava: si scrive `Start()`. Per aprire
una pagina dal programma, passare l'indirizzo a `Process.Start` (con `UseShellExecute`) dopo `StartAsync()`.

## Da 0.4 {#coming-from-0.4}

| Area | Cosa è cambiato |
|---|---|
| Sessioni, autenticazione | Una per server: `config.Sessions`, `config.Authentication`, `config.Credentials` al posto delle istanze statiche |
| Moduli | Rimossi: usa i [middleware](../guides/middleware.md). `RequestInterceptor` diventa `config.Use(...)`; un handler interceptor diventa `config.Use(...)` che legge `ctx.Handler`; i moduli globali e di servizio diventano codice attorno a `new Server(config)`. `"EnabledModules"` viene ignorato |
| Namespace | `HSB.Modules` (autenticazione) ora è `HSB.Auth` |
| Avvio | Gli errori vengono lanciati da `new Server` e `Start()` |
| Membri interni | `Terminal`, gli oggetti condivisi, gli helper di debug di `Request` e pochi altri non sono più pubblici; `HSB.Exceptions` non esiste più. L'elenco completo è nelle novità |
| Attributi | Le classi terminano in `Attribute` (`[Get]` non cambia; `GetCustomAttribute<Get>()` diventa `<GetAttribute>`) |
| Namespace | `HSB.Components.Controller` e `HSB.Components.Attributes` ora sono `HSB.Routing`; `HSB.OpenApi.models` è `HSB.OpenApi.Models` |
| Log | `config.Debug` (`Debugger`) è `config.Log` (`Logger`), con `Error`, `Warning`, `Info`, `Debug` |
| Configurazione | `SslSettings` → `Ssl`, `GlobalCors` → `Cors`, `OpenApiSettings` → `OpenApi`, `WebSocketOptions` → `WebSockets`. Le vecchie chiavi JSON vengono ancora lette |
| Enum | `SSL_PORT_MODE.DUAL_PORT` → `SslPortMode.DualPort`, `BLOCK_MODE.OKLIST`/`BANLIST` → `BlockMode.AllowList`/`BanList`, `TLSVersion.TLS_1_2` → `TlsVersion.Tls12`, `HttpProtocol.HTTP1_1` → `HttpProtocol.Http11`, `CookiePriority.LOW` → `CookiePriority.Low`. I numeri nei file JSON mantengono il significato |
| Risposte | `SendJson` → `Json`; `Json(string)` → `JsonText` (ti ferma il compilatore); `Json(o, status, includeFields, writeIndented)` e `Json(o, options, status)` → `Json(o, status, options)`; `Send(int)` ed `E404()` → `SendCode`; `Send(bytes)` → `SendRaw`; `SendObject` non esiste più |
| Richieste | `Url` → `Path`; `Headers` e `Parameters` sono in sola lettura; `GetBasicAuthInformation()` restituisce `(User, Password)`; il supporto OAuth 1.0 è rimosso |
| Sessioni | `Session.ExpirationTime` (tick) → `ExpiresAt` (`DateTimeOffset?`); `DefaultSessionExpirationTime` → `SessionLifetime` (`TimeSpan`; la vecchia chiave JSON viene ancora letta); `CreateSession(uuid, data)` non esiste più |
| Server | `GetConfiguration()` → la proprietà `Configuration` |
| TLS sperimentale | Rimosso, con `SslHandler` e `AllowExperimentalHsbTls` |
| Controller e handler | Un handler che HSB non può chiamare ora ferma il server all'avvio; vedi [Controlli all'avvio](../guides/routing.md#checked-at-start-up). Prefisso e route sono sempre uniti con una barra e corrispondono a segmenti interi; i valori di route sono decodificati; le route letterali vincono su quelle con `:nome` |

## Da 0.0.22 o precedenti {#coming-from-0.0.22-or-earlier}

| Area | Cosa è cambiato |
|---|---|
| Default di sicurezza | Gli header di sicurezza nelle risposte e la validazione delle richieste sono **attivi**. Le pagine incluse in `iframe` richiedono `Security.Headers.AddFrameOptionsHeader = false` o un valore diverso |
| Analisi delle richieste | Più rigorosa: richieste prima tollerate (`Host` mancante in HTTP/1.1, `Transfer-Encoding` strani, `Content-Length: +5`) ora ricevono `400` / `501` / `505` |
| WebSocket | Per i browser solo stessa origine, salvo `AllowedOrigins` / `GlobalCors` / `AllowAnyOrigin`; `[RequireAuth]` ora protegge gli endpoint `[Ws]`; limiti sui messaggi per connessione |
| Filtro IP | Ora funziona davvero (prima non veniva mai eseguito), e una allow list senza il suo file rifiuta tutti |
| Sessioni | Create dal primo `req.GetSession()` invece che a ogni richiesta |
| Connessioni | Il keep-alive HTTP/1.1 è attivo; `Response.Send(byte[])` (byte grezzi) chiude la connessione |
| Header | `SetHeader`, `AddCookie`, `Redirect` lanciano `ArgumentException` per valori con CR/LF/NUL |
| Errori | Le pagine `5xx` non includono più il testo dell'eccezione; attiva `config.Log.Enabled` per vederlo |
| TLS sperimentale | `SslHandler.Hsb` richiede `AllowExperimentalHsbTls = true` (entrambi rimossi nella 0.5) |
| File di configurazione | Le chiavi sono facoltative e senza distinzione tra maiuscole e minuscole; un file errato lancia `InvalidDataException` invece di terminare il processo |

## Checklist per ogni aggiornamento {#checklist-for-any-upgrade}

1. Leggi le «Breaking changes» di ogni versione intermedia.
2. Esegui i tuoi test con la nuova versione, compresi quelli con richieste grezze se dipendi dall'analisi dei casi limite.
3. Controlla gli header `Set-Cookie` e di cache che vedono i tuoi client (sessioni, `ETag`, `Cache-Control`).
4. Rifai il tuo benchmark: la gestione delle connessioni è dove le release cambiano di più.

## Distribuzione {#distribution}

HSB è pubblicato su [NuGet](https://www.nuget.org/packages/HSB) a partire dalla 1.0.0-beta.2; le release precedenti sono solo
[tag su GitHub](https://github.com/lorenzoconcas/HSB/tags). Referenzia una versione precisa, e cambiala dopo aver letto cosa è cambiato:

```bash
dotnet add package HSB --version 1.0.0-beta.2
```
