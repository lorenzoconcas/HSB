# HSB Versions

> Traduzione italiana di [VERSIONS.md](./VERSIONS.md). Il riferimento e' la versione inglese: in caso di differenze vale quella. Ultimo allineamento: 0.1.0-alpha.

This file documents the evolution of the HSB framework. Recent versions are described in detail to support migrations and maintenance; historical versions are summarized from the information available in the repository, examples, and previous roadmap.
HSB is still pre-1.0: until a stable release, APIs may change. The "Breaking changes" and "Migration notes" sections should always be checked before upgrading.
## 1.0.0-beta.2
Impostazioni predefinite più sicure, e un client che smette di leggere non può più tenere aperta una risposta per sempre. La prima versione pubblicata su [NuGet](https://www.nuget.org/packages/HSB).

### Cambiamenti incompatibili
- `OpenApi.Mode` è `Disabled` di default (era `Full`): niente `/openapi.json`, niente pagina Swagger su `/api` e niente file `openapi.json` se non richiesti.
- I token Bearer scadono 24 ore dopo la registrazione (prima non scadevano).

### Note di migrazione
- Per mantenere la descrizione dell'API, impostare `config.OpenApi.Mode = Mode.SwaggerOnly`, o `Mode.Full` per scrivere anche il file.
- Per un token registrato una volta all'avvio, passare `lifetime: Timeout.InfiniteTimeSpan` ad `AddBearerToken`, o impostare `config.Credentials.BearerTokenLifetime`.

### Sicurezza
- Il timeout di scrittura valeva solo per le scritture bloccanti. Un client che smetteva di leggere una risposta in streaming (`InitStream`/`AddStreamChunk`) o una qualsiasi risposta HTTP/2, o che non concedeva la finestra di flow control di HTTP/2, teneva occupati handler e connessione per sempre. Ora queste connessioni, o questi stream, vengono chiusi; le risposte HTTP/3 hanno lo stesso limite.

### Aggiunto
- `Credentials.BearerTokenLifetime`, il parametro `lifetime` di `AddBearerToken` e `AuthContext.ExpiresAt`.
- `Http.WriteTimeoutSeconds` (30 s), usato per le scritture al posto di `Http.KeepAliveTimeoutSeconds`.
- Una configurazione JSON può impostare `OpenApi.Mode`, `Path` e `FilePath`.

## 1.0.0-beta.1
La prima beta della 1.0: una nuova licenza e la libreria pronta per essere impacchettata.

### Cambiato
- Licenza: HSB passa dalla GNU GPL v3 alla [Mozilla Public License 2.0](./LICENSE.md). Le applicazioni che usano HSB non devono più essere rilasciate sotto GPL; i file di HSB, modificati o no, restano aperti. Le versioni precedenti restano sotto GPL v3. Il nome e il logo non sono coperti dalla licenza (si veda il readme).
- La versione si imposta in `HSB/HSB.csproj` (`Properties/AssemblyInfo.cs` non esiste più). La versione dell'assembly è `1.0.0.0`; il banner di avvio, l'intestazione `Server` e il piè delle pagine integrate mostrano `1.0.0-beta.1`.
- Le build Release sono deterministiche e hanno i simboli.

### Aggiunto
- Metadati del pacchetto NuGet (readme, icona, licenza, collegamento ai sorgenti, pacchetto dei simboli) e un workflow che crea il pacchetto e lo pubblica solo su richiesta. Questa versione non è stata pubblicata su NuGet.

## 0.5.5
Date HTTP corrette, un README per ogni esempio compreso il nuovo FileDrop, e BackofficeDemo rinnovato.

### Cambiamenti incompatibili
- `Server.Start` e `Server.StartAsync` non hanno più il parametro `openInBrowser`. Non funzionava: l'indirizzo passato al sistema era malformato.

### Note di migrazione
- Sostituire `Start(true)` con `Start()` (e `StartAsync(true)` con `StartAsync()`). Per aprire una pagina dal programma, chiamare `Process.Start(new ProcessStartInfo("http://localhost:8080/") { UseShellExecute = true })` dopo `StartAsync()`.

### Corretto
- Le intestazioni `Date` e `Last-Modified` predefinita riportavano l'ora locale della macchina dichiarandola `GMT`; ora sono in UTC.
- Esempi: `FormHandling` non inserisce più nella pagina il testo inviato senza codificarlo, e `AjaxRequest` serve solo la propria cartella `wwwroot` invece di quella corrente, sorgenti compresi.
- `BackofficeDemo`: gli stati degli ordini arrivavano come numeri e rompevano la dashboard; l'esportazione CSV non inviava il token; cambiando pagina le notifiche in tempo reale si moltiplicavano.

### Aggiunto
- L'esempio `FileDrop` (login con sessione, ruoli, upload in streaming, aggiornamenti in tempo reale via WebSocket) e un README per ogni esempio, con un indice in `Examples/`.

### Cambiato
- `BackofficeDemo`: dipendenze del frontend aggiornate (chiuse due segnalazioni di sicurezza, Tailwind CSS 4) e grafica rifatta come il sito di HSB, con tema chiaro e scuro.

## 0.5.4
Una correzione di sicurezza per l'autenticazione dei WebSocket, il rinnovo della sessione per il login e la guida per sviluppatori in italiano.

### Sicurezza
- `[RequireAuth]` sull'handler passato a `config.WebSocket(...)` veniva ignorato senza avvisi: chiunque poteva collegarsi. Ora viene controllato durante l'handshake, come sui metodi `[Ws]`.

### Aggiunto
- `Configuration.GetWebSocketEndpoint(path)` restituisce un endpoint, anche quelli dei controller `[Ws]`, per inviare alle sue connessioni da fuori.
- `Request.RegenerateSession()` dà alla sessione un id nuovo mantenendone gli attributi (per il login), e `Request.DestroySession()` la chiude e cancella il cookie (per il logout). La guida mostra un login completo con la sessione.

### Cambiato
- Nuovo logo e nuove pagine integrate: la home rimanda alla documentazione, e le pagine di errore e l'elenco dei file ne condividono lo stile. Portano un'icona incorporata, salvo che sia impostato `CustomServerName`. La libreria pesa circa 240 KB in meno.
- La guida per sviluppatori è disponibile anche in italiano, con il cambio lingua nell'intestazione. Le icone dei riquadri di nota e avviso sono allineate al titolo e ne prendono il colore.

### Corretto
- Il titolo delle pagine di errore era `#404`, e mancava il viewport per i telefoni.

## 0.5.3
Correzioni per le pagine statiche: il charset che dichiarano e i metodi che accettano.

### Modifiche incompatibili
- File statici, risorse incorporate e `/` (se nessuna rotta lo gestisce) rispondevano a qualsiasi metodo con il contenuto, come a una `GET`. I metodi diversi da `GET` e `HEAD` ora ricevono `405` con `Allow: GET, HEAD`.

### Corretto

- `/` serviva l'`index.html` statico dichiarando `charset=us-ascii` pur inviando UTF-8, rompendo gli accenti nella pagina e nei suoi script. Ora è servito come ogni altro file statico (così com'è, con validatori, intervalli e compressione).
- `SendHtmlFile` dichiara sempre l'UTF-8 che invia, e non risponde più `500` per file più corti di quattro byte.
- `SendHtmlContent` scrive la pagina nella codifica che dichiara.
- Senza cartella statica configurata, `/` poteva servire un `index.html` trovato nella radice del disco.

### Documentation
- Undici nuovi esempi, ognuno come minimal routes o come controller, con un unico selettore per tutto il sito; i test verificano che le due versioni si comportino allo stesso modo.

## 0.5.2
La pagina delle API permette di provare un server: autorizzazione e corpo delle richieste sono descritti.

### Added
- Il documento OpenAPI descrive il corpo JSON letto con `[NamedParameter(body: true)]`: Swagger UI lo propone pronto da compilare.
- Il documento OpenAPI descrive `[RequireAuth]`: "Authorize" in Swagger UI propone gli schemi accettati dalle rotte protette (Bearer, Basic, API key), con i ruoli ammessi e le risposte `401`/`403`.

### Fixed
- "Authorize" compariva senza nulla dentro; ora compare solo quando c'è qualcosa da autorizzare.

## 0.5.1
La pagina delle API torna a funzionare, e le rotte minimali accettano parametri.

### Added
- Le rotte minimali accettano segmenti `:nome`, come quelle dei controller: `config.Get("/items/:id", ...)`.

### Breaking changes
- Una rotta minimale con un segmento che inizia per `:` prima corrispondeva a quel testo alla lettera; ora il segmento è un parametro.

### Fixed
- Le risposte documentate con `[ApiResponse]` producevano riferimenti irrisolvibili ("Resolver error at responses.200.$ref"). Una risposta con un tipo ora descrive il corpo JSON, liste comprese, e una senza tipo ha solo la descrizione. Vengono letti anche gli attributi sulle rotte minimali, e due classi con lo stesso nome non impediscono più l'avvio del server.
- La pagina delle API (`/api`) mostrava "Unable to render this definition": caricava una Swagger UI precedente a OpenAPI 3.2. Ora carica la 5.36.0, con hash di integrità.

## 0.5.0
La candidata alla 1.0: l'API pubblica è stata rivista e chiusa. L'aggiornamento dalla 0.4 richiede modifiche, elencate sotto "Breaking changes" e nella guida all'aggiornamento.
### Security
- Una seconda risposta alla stessa richiesta (due `Send`, o un'eccezione dopo l'invio) veniva scritta sulla connessione persistente e ricevuta dal client come risposta alla richiesta successiva; dietro un proxy che condivide le connessioni, anche da un altro client. Ora viene scartata con un avviso. Una risposta il cui contenuto non può essere inviato per intero chiude la connessione. Sono coinvolte le versioni dalla 0.1.0 alla 0.4.2.
- `Http.BodyReadTimeoutSeconds` e `Upload.TimeoutSeconds` non scattavano mai, perché i timeout di ricezione del socket non valgono per le letture asincrone: un client che annunciava un corpo e poi taceva teneva aperta la connessione (e un posto per gli upload) a tempo indeterminato. Ora entrambi sono applicati tra una lettura e l'altra, con `408`.
- Svuotare `EnabledModules` (anche da file JSON) disattivava in silenzio `[RequireAuth]`, lasciando aperte le rotte protette. L'autenticazione è ora un passo fisso del server.
### Added
- Regole di compatibilità per la 1.0 e un test che tiene l'elenco dell'API pubblica.
- `Response.JsonText` e `config.Log.Sink` per collegare un'altra libreria di log.
- `RequestContext.Handler`: i middleware possono leggere gli attributi dell'handler che risponderà; i parametri di rotta sono già valorizzati.
- La registrazione dei controller si può scegliere per server: `config.DiscoverControllers`, `config.AddController<T>()`, `[Controller(AutoDiscover = false)]`. I controller disposable vengono rilasciati dopo la richiesta; gli handler minimali accettano `Configuration` e valori `[NamedParameter]`.
- Lettura in streaming del corpo: una rotta marcata `[StreamBody]` (con `MaxBytes` opzionale) legge da `Request.BodyStream` man mano che i dati arrivano, dopo middleware e autenticazione, con `100 Continue` ritardato. Funziona su HTTP/1.1, HTTP/2 e HTTP/3: sui protocolli multiplexati il client riceve nuovo credito di flusso solo man mano che l'handler legge.
### Fixed
- I file statici con spazi o caratteri non ASCII nel nome rispondevano sempre `404`. Una cartella statica inesistente è ora segnalata con un avviso all'avvio.
- Modalità elenco file (`ListFiles`, `--listFiles`): ogni elenco era seguito da un `404` di troppo sulla stessa connessione, e il collegamento `..` poteva puntare alla cartella stessa.
- HTTP/2: i trailer inviati da un client dopo che il server aveva già risposto chiudevano l'intera connessione.
- HTTP/3: due stream di controllo o QPACK arrivati insieme potevano essere accettati entrambi invece di chiudere la connessione.
- La creazione del certificato di debug poteva bloccarsi per sempre: l'output di `openssl` era reindirizzato ma mai letto, e una volta riempito il buffer (pochi KB, facili da raggiungere su Windows) nessuna delle due parti proseguiva.
- Controller: `[NamedParameter]` insieme a un parametro `Request` o `Response` rispondeva sempre `500`, come un valore facoltativo assente, un valore non convertibile (ora `400`) e ogni parametro `body: true`. I decimali dipendevano dalla cultura della macchina.
- Controller: `[Controller(..., enabled: false)]` veniva servito comunque; un metodo con due attributi di rotta impediva l'avvio; un controller sotto `/` o con una rotta senza `/` iniziale non era raggiungibile; due controller con lo stesso prefisso potevano nascondersi a vicenda; un prefisso combaciava anche a metà di un segmento.
- Più server avviati insieme con `UseDebugCertificate` potevano fallire mentre uno creava il certificato che un altro stava leggendo.
### Breaking changes
- La modalità elenco file si comporta come `python -m http.server`: una cartella con `index.html` o `index.htm` lo serve, le cartelle vengono reindirizzate alla forma con la barra finale, le voci sono ordinate e le rotte registrate ora hanno la precedenza (prima la modalità le sostituiva).
- `SslConfiguration.PortMode` è una proprietà; `Configuration.WebSocketRouteAdded` non è più pubblico.
- Richieste e sessioni: rimosso `Request.Url` (usare `Path`); `Headers` e `Parameters` sono in sola lettura; `GetBasicAuthInformation` restituisce una tupla con nomi; rimosso OAuth 1.0; `Session.ExpirationTime` è `ExpiresAt`; `DefaultSessionExpirationTime` è `SessionLifetime`; rimosso `SessionManager.CreateSession(uuid, dati)`; `Server.GetConfiguration()` è la proprietà `Configuration`.
- Risposte: `Json(object, status, options)` è l'unico modo di serializzare e `JsonText` invia JSON già pronto (`Json(string)` è ora un errore di compilazione); rimossi `SendJson`, `Send(int)`, `E400`, `E401`, `E404`, `E500`, `SendObject`; `Send(byte[])` è `SendRaw`.
- Rinominati: le classi degli attributi finiscono in `Attribute`; `HSB.Components.Controller` e `HSB.Components.Attributes` sono `HSB.Routing`; `HSB.OpenApi.models` è `HSB.OpenApi.Models`; `Debugger`/`config.Debug` sono `Logger`/`config.Log` con `Error`, `Warning`, `Info`, `Debug`; `SslSettings`, `GlobalCors`, `OpenApiSettings`, `WebSocketOptions` (proprietà di `Configuration`) sono `Ssl`, `Cors`, `OpenApi`, `WebSockets`; i nomi degli enum seguono le convenzioni .NET (`SslPortMode.DualPort`, `BlockMode.AllowList`, `TlsVersion.Tls12`, `HttpProtocol.Http11`, `CookiePriority.Low`); i campi pubblici sono diventati proprietà. Le vecchie chiavi JSON sono ancora lette.
- Non più pubblici: i metodi `FromJson` delle classi di opzioni (il JSON si carica con `Configuration`); `Request.Dispose` (non è più `IDisposable`), `ValidRequest`, `IsValidRequest`, `InvalidStatusCode`, `InvalidReason`, `FullPrint`, `DumpRequest`, `DumpBody`, `GetRawRequestText`, `RawHeaders`; `Terminal`, `BgColor`, `FgColor`; `SslConfiguration.TryLoadDebugCertificate`, `GetCertificate`, `IsDebugModeEnabled`; gli oggetti condivisi di `Configuration`; i costruttori di `FormPart`, `FilePart`, `Form`, `MultiPartFormData` e `FormPart.Build`. Il namespace `HSB.Exceptions` non esiste più: vengono lanciate eccezioni standard.
- I moduli sono rimossi (`[Module]`, `[ModuleInvokeMethod]`, `ModuleType`, `ModuleExitCode`, `ModuleInfo`, `EnabledModules`): usare i middleware. Filtro IP, autenticazione, OpenAPI ed elenco file sono passi interni. Il namespace `HSB.Modules` è ora `HSB.Auth`.
- Rimossi: `Configuration.MaxConnections`, `RequestMaxSize` (la chiave JSON è ancora letta; usare `Http.MaxBodySizeBytes`), `EmbeddedPaths`, il costruttore posizionale di `Configuration`, `HideBrandingOnStartup`, `GetRawArguments` (usare `ListFiles`), `AddExpressMapping`, `Debugger.Port`, `Debugger.Address`, `Debugger.UseDebugCertificate`, `InvalidConfigurationParameterException`.
- Gli errori di avvio sono eccezioni: `new Server` e `Server.Start` non terminano più il processo né si limitano a registrarli.
- Controller e handler sono controllati alla registrazione: tipi di parametro non supportati, `async void`, valori di ritorno, metodi di rotta statici, costruttore pubblico mancante e rotte duplicate tra controller ora generano un'eccezione all'avvio.
- Routing: le rotte scritte per esteso vincono su quelle con `:nome`, la barra finale non conta mai, i valori di rotta sono decodificati (tranne `%2F`) e `[RequireAuth]` viene eseguito prima di leggere i parametri. Rimosso `RequestParameterAttribute`; i campi degli attributi di rotta sono diventati proprietà.
- Sessioni e autenticazione appartengono al server e non al processo. Sostituire `AuthenticationSettings.Instance` con `config.Authentication`, `AuthenticationManager.Instance` con `config.Credentials` (o `req.Credentials` dentro un handler) e `SessionManager.GetInstance()` con `config.Sessions` (o `req.Sessions`). Due server li condividono solo se si assegna lo stesso oggetto a entrambi. `config.Authentication` ora si può impostare nella configurazione JSON; le credenziali non vi vengono mai scritte.
- Rimosso il gestore TLS sperimentale, con `SslConfiguration.SslHandler`, `SslConfiguration.AllowExperimentalHsbTls`, l'enum `SslHandler` e `NonHttpRequestException`. Eliminare quelle assegnazioni: il TLS è fornito da .NET. Le stesse chiavi in una configurazione JSON vengono ignorate. Uno stack TLS proprio del framework è previsto per la 2.0.

## 0.4.2
Versione corrente indicata in `HSB/Properties/AssemblyInfo.cs`.
### Security
- Con il gestore TLS nativo, una connessione con handshake TLS fallito non veniva chiusa: il server continuava a leggere lo stesso socket **in chiaro** e serviva le richieste trovate, che gli handler vedevano come richieste TLS. Un client poteva così aggirare i requisiti TLS della porta HTTPS (versioni del protocollo e, per la stessa via, un certificato client obbligatorio). Ora la connessione viene chiusa. Aggiornare se il TLS termina in HSB.
### Fixed
- HTTP/3 su macOS con `libmsquic` di Homebrew: tutti gli handshake fallivano perché la chiave del certificato non era esportabile. Su macOS i client devono collegarsi con un nome host (SNI), non con un indirizzo IP.
### Documentation
- Supporto post-quantum per piattaforma (guida TLS), HTTP/3 su macOS, nuova roadmap (0.5 chiude le API, TLS proprio nella 2.0, QUIC proprio nella 2.1) e piano dello stack TLS.

## 0.4.1
Versione precedente (tag `v0.4.1`).
### Fixed
- Solo suite di test (nessuna modifica alla libreria): i test di protocollo HTTP/3 accettano l'errore di socket che Windows riporta al posto del codice di errore QUIC quando il server chiude una connessione, e il test del limite di connessioni attende la registrazione delle connessioni invece di usare un ritardo fisso.

## 0.4.0
Versione precedente (tag `v0.4.0`).
### Added
- **HTTP/3** (RFC 9114) su QUIC, da attivare con `HttpVersions.Http3`: il server ascolta sulla porta HTTPS via UDP (`server.Http3Port` dice quale). Servono TLS e il supporto QUIC di .NET: Linux con `libmsquic`, Windows 11 / Server 2022 o successivi. macOS non e' supportato da .NET; su una piattaforma senza QUIC il server scrive un avviso e parte senza HTTP/3.
- Compressione degli header QPACK (RFC 9204) con la sola tabella statica e nessuna tabella dinamica (capacita' annunciata a 0), riusando il coder Huffman di HPACK.
- Annuncio `Alt-Svc` sulle risposte HTTP/1.1 e HTTP/2 su TLS, cosi' i browser passano a HTTP/3 (`config.Http.Http3.AdvertiseAltSvc`, `AltSvcMaxAgeSeconds`).
- `config.Http.Http3` (`Http3Options`): stream concorrenti, timeout di inattivita' e il limite di richieste annullate che disconnette i client in stile Rapid Reset con `H3_EXCESSIVE_LOAD`.
- Protezioni di protocollo: regole su stream di controllo e critici, posizione dei frame, validazione delle richieste condivisa con HTTP/2 (pseudo-header, header specifici della connessione, content-length), limite del body con `413`, buffering limitato per connessione.
- Pagina "HTTP/3" nella guida sviluppatori.
- Sviluppo su Linux da Mac: `Scripts/Dockerfile.linux-quic` e `Scripts/test-linux.sh` eseguono i test in un container con libmsquic. La CI installa libmsquic su Ubuntu; i test HTTP/3 vengono saltati sulle piattaforme senza QUIC.
### Changed
- Interno: la traduzione delle risposte da HTTP/1 a protocolli multiplexati e' condivisa da HTTP/2 e HTTP/3 (`StreamResponseTransport`).
- `Request.GetSocket()` lancia `NotSupportedException` per le richieste HTTP/2 e HTTP/3 (non hanno un socket proprio). I WebSocket non cambiano (HTTP/1.1).
### Known limitations
- HTTP/3 e' disattivato di default; si abilita con `config.Http.Versions`.
- Come HTTP/2: il body delle richieste e' bufferizzato per intero prima dell'handler; niente WebSocket su HTTP/3; niente server push, priorita', `CONNECT`, 0-RTT o tabella dinamica QPACK.
- QUIC in se' viene da .NET (msquic): uno stack QUIC proprio del framework e' previsto per la 1.1.

## 0.3.1
Versione precedente (tag `v0.3.1`).
### Fixed
- HTTP/2: quando una connessione viene chiusa per un errore di protocollo o un abuso, il frame `GOAWAY` poteva andare perso (il TCP rispondeva con un reset perche' c'erano ancora dati non letti). Ora il server smette di inviare e scarta i dati in arrivo per un tempo breve e limitato prima di chiudere, cosi' l'altro lato riceve il codice di errore.

## 0.3.0
Versione precedente (tag `v0.3.0`).
### Added
- `config.Http.Versions` (`HttpVersions`, chiave JSON `versions`): le versioni del protocollo che il server parla. Il default e' `Http11`; aggiungi `Http2` per abilitare HTTP/2. HTTP/1.1 non si puo' disattivare.
- Codec di compressione degli header HPACK (RFC 7541), per ora interno: decoder con tabella dinamica, limiti di dimensione e controllo rigoroso del padding Huffman, ed encoder che non indicizza mai i segreti. Verificato con tutti gli esempi dell'appendice C della RFC.
- **HTTP/2** (RFC 9113), da attivare con `config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2`: negoziazione ALPN su TLS (gestore nativo), "prior knowledge" in chiaro con `config.Http.AllowCleartextHttp2`, multiplexing degli stream, HPACK, controllo di flusso nei due sensi, trailer, HEAD, risposte in streaming e annullamento da parte del client. Le richieste passano dalla pipeline esistente, quindi limiti, routing, middleware, compressione, range e file statici si comportano come su HTTP/1.1. Il body della richiesta e' bufferizzato per intero prima dell'handler; i WebSocket restano su HTTP/1.1.
- `config.Http.Http2` (`Http2Options`): concorrenza, finestre di controllo di flusso, dimensioni di frame e blocchi di header, e i limiti anti-abuso (Rapid Reset, flood di frame di controllo, flood di CONTINUATION) che chiudono la connessione con `GOAWAY ENHANCE_YOUR_CALM`.
- Pagina "HTTP/2" nella guida sviluppatori.
### Changed
- Interno: `Response` non parla piu' direttamente con il socket o con lo stream TLS, ma scrive tramite un `IResponseTransport`. E' la base per HTTP/2, dove piu' risposte condividono una connessione. Nessun cambio di comportamento (i 338 test esistenti passano invariati; il benchmark resta nel rumore rispetto alla 0.2.0).
### Fixed
- Con indirizzo di ascolto "qualsiasi", il listener HTTPS di un server `DUAL_PORT` accettava solo client IPv6 (le connessioni IPv4 alla porta HTTPS venivano rifiutate); ora e' dual-stack come il listener HTTP.
### Known limitations
- HTTP/2 e' disattivato di default; si abilita con `config.Http.Versions`.
- Su HTTP/2 il body delle richieste e' bufferizzato per intero prima dell'handler (limitato da `MaxBodySizeBytes` per connessione). Non e' possibile leggere il body in streaming mentre arriva.
- Gli upgrade WebSocket restano solo HTTP/1.1 (RFC 8441 non implementata). Server push, priorita' e `CONNECT` non sono supportati.
- Il gestore TLS sperimentale di HSB non ha ALPN, quindi serve solo HTTP/1.1.

## 0.2.0
Versione precedente (tag `v0.2.0`).
### Focus
- L'API pubblica e' ora quella che un'applicazione deve usare: 63 tipi interni non sono piu' pubblici (da 146 a 83 tipi pubblici), i membri hanno nomi coerenti e il riferimento API generato elenca solo cio' su cui si puo' contare. E' la release che permette alla 1.0 di congelare l'API. Lo stack TLS personalizzato e' passato in fondo alla roadmap, subito prima della 1.0.
### Breaking changes
- **Tipi non piu' pubblici:** `Utils.*` (compresi `PathUtils`, `ResourceUtils`, `ClassUtils`...), `Constants.TLS.Manual.*` (`Tls12Handler`, `TlsCrypto`...), `TlsConnection`, `Constants.WebSocket.*`, `MimeTypeUtils`, `ServerErrors`, `DefaultPages.*`, i moduli incorporati (`Authentication`, `Filter`, `FileLister`, `OpenApi`), `InternalModule`, `ModuleManager`, `Frame`, `Message`, `WebSocketRouter`, le tabelle delle rotte (`Map`, `ExpressMap`, `RoutableMethod`, `RoutableMethodType`), `HttpUtils`, `OpenApiBuilder` e le classi del modello OpenAPI diverse da `Info`, `Contact` e `License`. Anche i costruttori di `Request` e `Response`, `Configuration.GetDetectedRoutes` / `SetRoutes` / `WebSocketRouter` / `ExpressRouteAdded` e `Server.GetRoutes()` sono interni. Se ne usavi uno, segnalaci per cosa: aggiungeremo il modo supportato all'API pubblica.
- I membri di **`Cookie`** sono proprieta' con nomi standard: `name` -> `Name`, `value` -> `Value`, `expiration` -> `Expires`, `path` -> `Path`, `priority` -> `Priority`, `secure` -> `Secure`, `HttpOnly` resta, `sameSite` -> `SameSitePolicy`. `ToString()` ora lancia `ArgumentException` per un nome o un valore che potrebbe aggiungere attributi o righe (`;`, caratteri di controllo, spazi nel nome).
- I membri di **`Debugger`** (`config.Debug`) sono proprieta': `enabled` -> `Enabled`, `verbose` -> `Verbose`, `port` -> `Port`, `address` -> `Address`, `logPath` -> `LogPath`, `logLevel` -> `LogLevel`. Le sue chiavi JSON sono opzionali e senza distinzione tra maiuscole e minuscole.
- `Configuration`, `SslConfiguration`, `FormPart` e `Request` (`IsTls`, `IsValidRequest`, `ValidRequest`) espongono proprieta' invece di campi pubblici (compatibile a livello di sorgente, non di binario). `Request.IsValidRequest` e `ValidRequest` non sono piu' assegnabili dal codice utente.
- Rimossi `Server.Main()` (un messaggio per chi eseguiva la libreria come programma) e `jwt.cs`, che era tutto commentato.
- Le applicazioni di questo repository (`Runner`, `Bootstrapper`, `Experiments/WebSockets`) vedono gli interni della libreria tramite `InternalsVisibleTo`; non fa parte dell'API.
### Changed
- L'handler TLS sperimentale resta opt-in e incompleto; finirlo e' ora l'ultima voce prima della 1.0 (ordine previsto: 0.3 HTTP/2, 0.4 HTTP/3, poi lo stack TLS).
### Known limitations
- `AuthenticationSettings.Instance`, `AuthenticationManager.Instance` e `SessionManager.GetInstance()` sono ancora validi per l'intero processo, quindi piu' server nello stesso processo li condividono.
## 0.1.2
Versione precedente (tag `v0.1.2`).
### Focus
- Casi limite HTTP (HEAD, 100-continue, richieste condizionali, range, compressione), il sito di documentazione per sviluppatori e una serie di correzioni emerse mentre lo si scriveva.
### Added
- **Documentazione per sviluppatori** su <https://lorenzoconcas.github.io/HSB/developers/>: guide, un riferimento della configurazione generato dal codice, il comportamento HTTP, raccomandazioni e un riferimento API generato dalla documentazione XML. I sorgenti sono in `docs-src/developers`, `Tools/DocsBuilder` genera `docs/developers`; il codice nelle pagine e' compilato e testato (`Tests/HSB.Tests/Samples`). `SECURITY.md` spiega come segnalare le vulnerabilita'.
- `Request.Cookies` (i cookie inviati dal client) e `Form.Keys` / `Form.TryGet`.
- **HEAD**: una richiesta HEAD senza rotta propria e' servita dalla rotta GET, con gli header del GET (compreso `Content-Length`) e senza body; la connessione resta aperta. Una rotta esplicita `config.Head(...)` ha la precedenza.
- **`Expect: 100-continue`**: il server invia `100 Continue` prima di leggere il body (dopo il controllo del limite di dimensione); ogni altra aspettativa riceve `417`.
- **File statici**: `ETag` e `Last-Modified` derivati dal file, `If-None-Match`/`If-Modified-Since` risolti con `304`, range di byte singoli con `206` (`If-Range` supportato, `416` con `Content-Range: bytes */N` se non soddisfacibile), `Accept-Ranges: bytes` e un opzionale `Configuration.StaticCacheControl`. Vale per ogni `Response.SendFile(path)`.
- **Compressione delle risposte** (gzip e Brotli), opt-in con `Configuration.Compression` (`Enabled`, `MinSizeBytes`, `MimeTypes`, `Level`, `MaxStaticFileBytes`, chiave JSON `compression`). Negoziata con i q-value di `Accept-Encoding`; aggiunge `Vary: Accept-Encoding` e un ETag distinto per codifica nei file statici. Stream, range e contenuti gia' codificati non vengono mai compressi. Leggi la nota sull'attacco BREACH nella documentazione prima di attivarla per pagine che mescolano segreti e input dell'utente.
### Fixed
- `Configuration.SaveToJson` scriveva un file che `LoadFromJson` non riusciva a leggere e un errore di parsing terminava il processo. Le chiavi JSON ora sono opzionali (un file elenca solo cio' che cambia) e senza distinzione tra maiuscole e minuscole, valgono sia `maxBodySize` sia `MaxBodySizeBytes` e un file errato lancia `InvalidDataException` indicando la proprieta'. Una configurazione caricata da JSON non riceve piu' una policy CORS che permette tutto, salvo chiavi CORS esplicite.
- `config.Use(async (ctx, next) => ...)` (la forma del README) non compilava perche' due overload corrispondevano.
- `Form` andava in errore con un campo senza valore, troncava i valori con `=` e non decodificava i percent; i valori dei cookie con `=` (base64) venivano troncati.
- CORS confrontava i nomi degli header con distinzione tra maiuscole e minuscole, ma i browser li inviano in minuscolo: i preflight fallivano per `Content-Type` configurato.
- OpenAPI scriveva i parametri di percorso come `:id`; ora sono `{id}` e dichiarati come parametri di percorso obbligatori.
- `BlockMode`, `IpAutoblock`, `CustomServerName`, `PublicUrl`, `ServeEmbeddedResource`, `EmbeddedResourcePrefix` e `DefaultSessionExpirationTime` si potevano impostare solo da JSON; ora sono membri impostabili.
- Registrare due metodi sullo stesso percorso (per esempio `config.Get("/users")` e `config.Post("/users")`) faceva lanciare un'eccezione al costruttore di `Server` durante la generazione del documento OpenAPI; le operazioni ora sono unite in un solo path item.
- `304 Not Modified` era trattato come un redirect e falliva per `Location` mancante; solo 301/302/303/307/308 ne hanno bisogno.
- Le status line usavano la frase segnaposto `Status` per la maggior parte dei codici (206, 416, 417, 505, ...); ora tutti i codici registrati hanno la frase standard.
## 0.1.1
Versione precedente (tag `v0.1.1`).
### Focus
- Ciclo di vita del server (avvio/arresto/drenaggio) e un guadagno di throughput di 10x creando le sessioni su richiesta.
### Added
- **Ciclo di vita del server:** `Server.StartAsync()` (ritorna quando i socket sono in ascolto, lancia eccezione se il bind fallisce), `Stop()`/`StopAsync(drainTimeout)` e `Dispose()`. Lo stop chiude i listener, chiude subito connessioni persistenti inattive e WebSocket, lascia finire le richieste in corso (le loro risposte dicono `Connection: close`) e chiude a forza il resto dopo il timeout di drenaggio (default 10 s). Per il monitoraggio ci sono `IsRunning` e `OpenConnections`. `Start()` continua a bloccare, ora fino a quando il server viene fermato; un server fermato non si puo' riavviare.
### Changed
- **Le sessioni sono create su richiesta.** Ogni richiesta senza cookie di sessione creava una sessione nello store e un `Set-Cookie`; ora la sessione nasce alla prima chiamata a `Request.GetSession()` (da chiamare prima di inviare la risposta), quindi il traffico API non costa nulla. Uno store pieno non si riesamina piu' da capo per ogni nuovo visitatore. Insieme al keep-alive ha portato `/health` da circa 2.400 a circa 64.000 richieste/s nel benchmark riproducibile.
- Un WebSocket chiuso dal server viene interrotto dopo 1 s se il peer non risponde al frame Close.
### Fixed
- L'accept loop sopravvive agli errori transitori di accept (per esempio file descriptor esauriti) invece di terminare in silenzio.
- Uno store di sessioni pieno non si riesamina piu' da capo per ogni nuovo visitatore.
### Breaking changes
- `Request.GetSession()` crea la sessione (e il suo cookie) al primo uso: chiamalo prima di inviare la risposta, altrimenti il cookie non puo' essere aggiunto.
## 0.1.0
Versione precedente (tag `v0.1.0`).
### Focus
- Prima release dopo la revisione di sicurezza della 0.1.0-alpha: keep-alive HTTP/1.1, preflight CORS, benchmark riproducibili, file sorgente grandi divisi per responsabilita' e gli interventi [MEDIUM]/[LOW] rimanenti.
### Breaking changes (rispetto alla 0.1.0-alpha)
- Le connessioni sono persistenti di default: client e proxy devono rispettare `Connection: close`; con `Http.EnableKeepAlive = false` si torna al comportamento precedente.
- Il codice che scrive byte grezzi con `Response.Send(byte[])` continua a funzionare ma poi chiude la connessione; i metodi con framing (`Send`, `SendFile`, `SendJson`, ...) la mantengono aperta.
### Migration notes
- Aggiornando dalla 0.0.22 leggi anche i "Breaking changes" della 0.1.0-alpha qui sotto (default sicuri, policy same-origin dei WebSocket, parsing delle richieste piu' rigido).
### Added
- **Keep-alive HTTP/1.1** (connessioni persistenti), attivo di default: piu' richieste sulla stessa connessione, le richieste in pipeline ricevono risposta in ordine e `Http.EnableKeepAlive`, `Http.MaxRequestsPerConnection` (default 1000) e `Http.KeepAliveTimeoutSeconds` (inattivita' tra richieste) lo controllano. HEAD, upgrade WebSocket, errori e `Response.Send(byte[])` grezzo chiudono la connessione. Benchmark su `/health`: da circa 2.400 a 6.400 richieste/s senza richieste fallite.
- Preflight CORS: le richieste `OPTIONS` con `Origin` e `Access-Control-Request-Method` ricevono `204`, `Access-Control-Allow-Methods`/`-Headers` e `Access-Control-Max-Age`; gli `ExposedHeaders` configurati sono inviati come `Access-Control-Expose-Headers`.
- `Scripts/benchmark.sh`: benchmark k6 riproducibile che salva l'ambiente accanto al risultato in `Documentation/benchmarks/`; `Documentation/Benchmark.md` sostituisce la vecchia cifra non riproducibile con un valore misurato e i suoi limiti.
- Test OpenAPI, `Documentation/README.md` (indice) e `Experiments/README.md`.
### Changed
- `Server`, `Request` e `Response` sono divisi in classi parziali per responsabilita' (nessun cambio di comportamento); `Server.cs` e' passato da 1740 a circa 410 righe.
- Il documento OpenAPI contiene sempre un oggetto `info` valido (titolo e versione `1.0.0` di default); i file `openapi.json` generati non sono piu' tracciati.
- Le request head sono sempre decodificate come UTF-8 (il reader le aveva gia' validate) e le pagine di errore mostrano la versione di HSB solo con il debugger attivo.
- Piani gia' rilasciati, note del benchmark 0.0.19 e documentazione del Servlet rimosso sono in `Documentation/archive/`; `tag-build.yml` esegue i test prima di caricare gli artifact.
### Fixed
- I redirect dichiarano ora `Content-Length: 0`, le risposte `204` non hanno piu' `Content-Length` e `SendObject` con un `byte[]` (risorse incorporate) invia status line e header corretti invece di byte grezzi.
- `SendCode`/`Redirect` non aggiungono piu' due byte spuri dopo gli header di una risposta vuota.
- L'autenticazione Basic impiega lo stesso tempo per utenti sconosciuti e per password errate.
### Known limitations
- Le risposte a HEAD contengono ancora un body e quindi chiudono la connessione.
- Lo stack TLS personalizzato e' incompleto (previsto per la 0.2).
## 0.1.0-alpha
Versione precedente (tag `v0.1.0-alpha`).
### Focus
- Prima alpha verso la 0.1.0: revisione di sicurezza della pipeline delle richieste, con correzioni, e prima vera suite di test automatici con CI.
### Security
- **Corretto un path traversal nel serving dei file statici.** Con `StaticFolderPath` impostato, una richiesta come `GET /../file` poteva leggere file fuori dalla cartella statica, perche' `PathUtils.IsUnsafePath` non riconosceva mai `/../`. I file statici ora sono risolti con un controllo di contenimento (`PathUtils.TryResolveUnderRoot`) e `IsUnsafePath` rileva i segmenti `..` in forma grezza e decodificata, con separatori `/` e `\`. Chi serve una cartella statica con la 0.0.22 o precedenti deve aggiornare.
- Il parsing della request head e' piu' rigido (hardening anti-smuggling): spazio prima dei `:` nel nome di un header, line folding obsoleto e caratteri di controllo nei valori sono rifiutati con `400`; `Content-Length` deve essere composto da sole cifre; un `Transfer-Encoding` diverso da `chunked` semplice (es. `chunked, gzip`) e' rifiutato con `501`; una versione HTTP sconosciuta riceve `505`; `Host` e' obbligatorio in HTTP/1.1.
- I body chunked ora limitano la lunghezza delle righe di dimensione/trailer e il numero di trailer, e rifiutano righe vuote dove ci si aspetta una dimensione di chunk.
- `Http.HeaderReadTimeoutSeconds` e' ora un limite totale per l'intero blocco di header e non piu' un timeout per singola lettura: i client lenti (Slowloris) vengono chiusi.
- Nuovo `Http.MaxConcurrentConnections` (default 4096): le connessioni oltre il limite vengono chiuse subito.
- **Corretto il bypass di autenticazione sui WebSocket.** `[RequireAuth]` (e ogni handler interceptor) era ignorato sugli endpoint `[Ws]` dei controller, quindi client anonimi potevano aprire il socket. Ora e' applicato prima dell'upgrade. L'upgrade richiede `GET` e un UTF-8 non valido nei messaggi di testo chiude la connessione con 1007.
- **Il filtro IP (allow/ban) ora viene eseguito davvero.** `ExecuteModule` usciva dopo il primo modulo di ogni tipo, quindi il modulo `Filter` (e l'autoblock degli IP) non girava mai; il ramo della ban list controllava inoltre il file sbagliato. Ora tutti i moduli di un tipo girano in ordine di `priority` e solo `Reject` interrompe la catena.
- **Sessioni:** lo store e' ora thread-safe, limitato (`SessionManager.MaxSessions`, default 100000), fa scadere le sessioni e usa token casuali a 128 bit; prima ogni richiesta senza cookie aggiungeva una voce eterna a un dizionario non thread-safe. Il cookie `hsbst` e' `HttpOnly`, `SameSite=Lax` e `Secure` su TLS; `Expires` e' ora in UTC e indipendente dalla cultura.
- **Header injection / response splitting:** `Response.SetHeader`, `AddCookie` e `Redirect` rifiutano CR, LF e NUL (`ArgumentException`) e la serializzazione degli header li rimuove come ultima difesa.
- **Pagine di errore:** il messaggio e' codificato HTML e le risposte 5xx non includono piu' il testo dell'eccezione ne' lo stack trace, salvo debugger attivo.
- **Upload:** `FilePart.SaveToDisk` usa solo l'ultimo segmento del nome file del client (percorsi assoluti e `..` potevano uscire dalla cartella di destinazione); nuovo `Upload.MaxParts` (default 1000).
- **Memoria:** i body con `Content-Length` sono allocati man mano che arrivano i dati, invece di riservare subito la dimensione dichiarata.
- **CORS** risponde con un solo `Access-Control-Allow-Origin` (`*` oppure l'origin validata della richiesta) piu' `Vary: Origin`.
- Modulo di directory listing (`--listFiles`): i percorsi sono contenuti nella cartella servita e i nomi sono codificati HTML.
- Handler TLS sperimentale: random del server e IV CBC usano un CSPRNG e il controllo Finished e' a tempo costante. Continua a non verificare i MAC dei record, un motivo in piu' per restare opt-in.
- **WebSocket:** le letture sono ora asincrone (un socket inattivo non occupa piu' un thread; 300 socket inattivi bloccavano le richieste HTTP per minuti), ogni connessione e' limitata a `MaxMessagesPerSecond` (200) frame dati e `MaxControlFramesPerSecond` (20) frame di controllo al secondo (chiusura 1008) e i limiti globale/per endpoint/per IP sono verificati e riservati in modo atomico.
- **L'Origin dei WebSocket e' sicura di default:** senza `AllowedOrigins` e senza policy CORS globale sono accettati solo handshake same-origin dei browser (blocca il cross-site WebSocket hijacking); con `WebSocketOptions.AllowAnyOrigin = true` si torna al vecchio comportamento. I client senza `Origin` non sono toccati.
- **Default sicuri:** gli header di sicurezza (`nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`) e la validazione delle richieste (path/query/cookie limitati, niente backslash o traversal codificato) sono ora attivi di default. Rate limiting e HSTS restano opt-in perche' richiedono una taratura per applicazione.
- **Liste IP:** `allowed_ips.txt` / `banned_ips.txt` sono in cache e rilette solo quando il file cambia; la allow list ora e' fail-closed se il file manca (passa solo `PermanentIpList`); le richieste rifiutate ricevono `403`; le scritture dell'autoblock sono serializzate, senza duplicati e limitate a 100000 voci.
### Changed
- L'handler TLS sperimentale HSB (`SslHandler.Hsb`) ora richiede `SslConfiguration.AllowExperimentalHsbTls = true`; senza, il costruttore di `Server` lancia un'eccezione. Quando e' attivo logga un avviso a runtime. Non e' stato sottoposto ad audit e non va usato in produzione.
### Breaking changes
- I client che inviano richieste senza `Host` in HTTP/1.1, usano valori di `Transfer-Encoding` diversi da `chunked` o inviano nomi di header malformati ricevono ora `400`/`501`/`505`.
- Le configurazioni con `SslHandler.Hsb` devono attivarlo esplicitamente (vedi sopra).
- `Response.SetHeader`, `AddCookie` e `Redirect` lanciano `ArgumentException` se il valore contiene CR, LF o NUL.
- Le pagine di errore 5xx sono generiche salvo debugger attivo; `Session.GetAttribute` restituisce `default` se la chiave manca e `SetAttribute` sovrascrive invece di lanciare; una lista CORS vuota risponde ora `Access-Control-Allow-Origin: *`.
- I browser che si collegano a un endpoint `[Ws]`/`WebSocket` da un'altra origin sono rifiutati salvo configurare `AllowedOrigins`, una policy CORS o `AllowAnyOrigin`; header di sicurezza e validazione delle richieste sono attivi di default (disattivabili con `Security.Headers.Enabled = false` / `Security.Validation.Enabled = false`); `BLOCK_MODE.OKLIST` senza `allowed_ips.txt` ora nega tutti tranne `PermanentIpList`.
### Tests and CI
- Nuovo progetto xUnit `Tests/HSB.Tests` (sostituisce `HSB.WebSocketRuntimeTests`): i 18 test runtime esistenti piu' test di regressione black-box su un server reale in-process (path traversal, rigidita' del parser, limiti chunked, deadline degli header, tetto connessioni, auth bearer 401/403, rate limiting, opt-in TLS).
- Nuovo workflow `.github/workflows/ci.yml`: build e test a ogni push su `main` e a ogni pull request (Ubuntu, macOS, Windows).
### Known limitations
- `Request.cs` rilegge ancora il blocco header con un secondo parser dopo la validazione di `HttpRequestReader`; vanno unificati.
- L'handler TLS HSB e' incompleto (non verifica MAC e padding dei record e usa lo scambio chiavi RSA): solo per studio. Completarlo come stack TLS di produzione, interno al framework, e' l'obiettivo della 0.2.
- Le risposte al preflight CORS non inviano ancora `Access-Control-Allow-Methods`/`-Headers`.
- Il rate limiting e' opt-in.
## 0.0.22
Versione precedente.
### Focus
- Release dedicata al primo vero layer di hardening security/runtime sopra il server streaming moderno.
- Introduce una pipeline middleware, controlli di request hardening, throttling avanzato e protezioni piu' forti su autenticazione e runtime mantenendo le API di routing correnti.
### Added
- Supporto al metodo HTTP `QUERY` conforme a RFC 10008 nel parsing request, nelle route minimal, negli attributi controller e nell'output OpenAPI 3.2.
- `Configuration.Query(...)`, `[Query(...)]` e `HttpMethod.Query`.
- Pipeline middleware request tramite `Configuration.Use(...)`.
- Contesto middleware per-request con:
  - `Request`
  - `Response`
  - `Configuration`
  - `Items` per-request
- Nuovo gruppo di configurazione `Security` con:
  - security headers di risposta
  - regole di validazione request
  - rate limiting token-bucket
- API per modificare header sulla singola response in `Response`:
  - `SetHeader(...)`
  - `RemoveHeader(...)`
  - `TryGetHeader(...)`
- Storage generico per-request su `Request`.
- Supporto al contesto autenticato tramite `AuthContext` e helper request per leggere il principal autenticato.
- Registrazioni strutturate per autenticazione con metadata identita' per:
  - bearer token
  - API key
  - utenti basic
- Opzioni di hardening WebSocket per:
  - origini consentite
  - header origin obbligatorio
  - subprotocol ammessi
  - limiti connessioni per IP
### Changed
- Le request QUERY richiedono ora `Content-Type` e mantengono il body disponibile agli handler.
- I documenti OpenAPI generati usano ora OpenAPI 3.2, che rappresenta nativamente le operazioni QUERY.
- Le request HTTP passano ora attraverso una pipeline middleware compilata prima del dispatch route.
- Gli handler minimal API e i metodi controller possono ora completare correttamente in modo asincrono quando restituiscono `Task` o `ValueTask`.
- Il parsing request puo' ora rifiutare prima pattern invalidi di host/path/query/cookie quando `Security.Validation` e' abilitato.
- Il rate limiting built-in puo' ora emettere header `Retry-After` e `X-RateLimit-*`.
- L'ammissione WebSocket puo' ora imporre regole piu' strette su origin/subprotocol prima del completamento dell'handshake.
- Il modulo authentication ora:
  - salva i dati dell'identita' autenticata sulla request
  - supporta autorizzazione a ruoli tramite `[RequireAuth(Roles = ...)]`
  - scrive risposte corrette `401` vs `403`
  - emette challenge `WWW-Authenticate` quando configurato
- L'esempio TokenAuthentication mostra ora un flusso auth configurato reale invece di generare un token fittizio dentro l'endpoint di login.
### Fixed
- Corretto `[Options(...)]`, che registrava erroneamente una route POST.
- Le request non valide mantengono ora lo specifico status 4xx e la relativa motivazione nella risposta del server.
- Corretto il comportamento degli handler async minimal route che prima venivano invocati senza await.
- Corretto il modulo authentication che prima si fermava a un semplice esempio booleano senza contesto autenticato sulla request.
- Corrette le risposte di autorizzazione: ruoli insufficienti producono ora `403 Forbidden` invece di una risposta genericamente unauthorized.
### Security
- Gli hardening header opzionali coprono ora controlli comuni come `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy` e HSTS opzionale.
- La validazione request opzionale puo' ora imporre allow-list sugli host e request-target piu' rigorosi.
- Il throttling opzionale per IP puo' ora rifiutare rate abusive prima dell'esecuzione della route.
- I controlli credenziali basic ora usano confronto a tempo costante.
- La validazione dell'handshake WebSocket puo' ora rifiutare origini sconosciute, origin mancanti, subprotocol non supportati e fan-out eccessivo per IP.
### Validation
- Build verificate:
  - `HSB/HSB.csproj`
  - `Examples/HelloWorld/HelloWorld.csproj`
  - `Examples/StreamingResponse/StreamingResponse.csproj`
  - `Examples/TokenAuthentication/TokenAuthentication.csproj`
  - `Runner/Runner.csproj`
### Known limitations
- I middleware sono append-only nell'API corrente: non esiste ancora un handle built-in per rimuoverli/disabilitarli dopo la registrazione.
- I module interceptor legacy restano parte del runtime per backward compatibility e convivono ancora con la nuova pipeline middleware.
- I metadata endpoint-aware non sono ancora esposti come uno stage middleware dedicato post-routing.
## 0.0.21
Versione precedente.
### Focus
- Release dedicata alla disciplina della memoria e alla pulizia prestazionale interna sopra l'architettura streaming della 0.0.20.
- Nessuna nuova feature lato utente e' stata introdotta in questa release.
### Added
- Helper interno condiviso per byte buffer pooled.
- Indicizzazione del dispatch route per metodo HTTP.
- Caching dei metadata route per i percorsi parametrizzati.
### Changed
- Il request reader HTTP usa ora buffer pooled per accumulare gli header e per lo scratch space di lettura.
- Il decoder chunked riusa buffer interni invece di allocare array nuovi durante il parsing.
- Il parsing multipart usa buffer pooled per i loop di copia file e accumulo campi form.
- I bridge manual TLS in lettura/scrittura evitano quando possibile allocazioni array per chiamata.
- Le letture body a lunghezza fissa riusano di nuovo il fast path diretto invece di passare sempre da `MemoryStream`.
- L'invio di file/stream HTTP riusa buffer pooled ed evita copie extra per chunk.
- Il route matching evita ora pipeline LINQ per request e costruzione regex per i percorsi parametrizzati.
### Fixed
- Ridotto il churn di allocazioni nei percorsi request, upload, chunked e response streaming.
- Ridotte le copie evitabili nell'output chunked e nelle risposte file in streaming.
- Ridotto l'overhead del dispatch route su set di route controller/minimal API piu' ampi.
### Known limitations
- La sandbox del repository non fornisce ancora prove complete con benchmark e soak test per confermare i miglioramenti prestazionali.
- Gli interni transport delle response usano ancora il path di scrittura esistente di `Response` invece dell'astrazione transport condivisa delle request.
## 0.0.20
Versione precedente.
### Focus
- Release dedicata al primo passaggio verso una vera architettura streaming.
- Il server usa ora una singola pipeline HTTP moderna invece di mantenere il vecchio doppio percorso di lettura body.
- Il parsing dei request body chunked e' ora supportato nel parser moderno, inclusi gli upload multipart.
### Added
- Astrazione transport unificata per socket plain, `SslStream` e handler TLS manuale.
- Reader HTTP streaming con astrazione dedicata per il request body.
- Decoder per request body chunked con enforcement dei limiti e consumo dei trailer.
- Entry point multipart basati su `Stream`, cosi' il parser puo' essere riusato oltre i body temp-file-backed.
- Test di regressione per:
  - lettura buffered body prefix
  - lettura body chunked
  - lettura multipart chunked
  - rifiuto di `Content-Length` in conflitto con `Transfer-Encoding: chunked`
### Changed
- Gli upload multipart nel percorso moderno vengono parsati direttamente dallo stream in ingresso senza fare prima lo spool completo del request body su un temp file intermedio.
- `Request` puo' ora ricevere un `MultiPartFormData` gia' costruito dalla pipeline server.
- Il parser HTTP tratta `Content-Length` come opzionale quando e' presente `Transfer-Encoding: chunked`.
- Le utility legacy duplicate di lettura request in `Server` sono state rimosse a favore della pipeline unificata reader/transport.
### Fixed
- Corretto il caso dei body a lunghezza fissa troncati: un disconnect a meta' lettura non viene piu' accettato silenziosamente come richiesta completa.
- Corretta la validazione del request reader per header non ripetibili duplicati e semantiche di transfer in conflitto.
- Migliorato il cleanup degli upload multipart parzialmente parsati quando il parsing fallisce a meta' stream.
### Known limitations
- Il backpressure lato request resta ancora coarse-grained e si basa sul semaphore upload invece che su uno scheduler streaming piu' profondo.
- Lo streaming response supporta gia' output chunked, ma gli interni del transport response non sono ancora completamente migrati all'astrazione condivisa.
- Stress test e benchmark pesanti esterni devono ancora essere rieseguiti fuori dalla sandbox del repository.
## 0.0.19
Versione precedente.
### Focus
- Release dedicata alla stabilita' di HTTP/WebSocket e all'hardening dell'upload multipart classico.
- Nessuna nuova feature lato utente e' stata introdotta in questa release.
- Upload streaming avanzato, upload NDJSON e parsing upload chunked sperimentale sono rinviati alla 0.0.20+.
### Added
- Limiti centralizzati `Http`:
  - dimensione massima body
  - numero massimo header
  - dimensione massima header
  - dimensione request line
  - timeout lettura header/body
- Limiti centralizzati `Upload`:
  - upload concorrenti massimi
  - percorso temp
  - dimensione massima file
  - dimensione massima campi form
  - timeout upload
- Logging strutturato per upload e ciclo di vita WebSocket:
  - `[UPLOAD][START]`
  - `[UPLOAD][PROGRESS]`
  - `[UPLOAD][DONE]`
  - `[UPLOAD][ERROR]`
  - `[WS][CONNECT]`
  - `[WS][DISCONNECT]`
  - `[WS][ERROR]`
### Changed
- Il parsing multipart ora usa buffering bounded e file temporanei invece di duplicare il payload interamente in RAM.
- `Response.SendFile(...)` ora effettua streaming da disco invece di caricare l'intero file in memoria.
- La lettura HTTP separa parsing header bounded e gestione body, con rifiuto anticipato di richieste invalide o troppo grandi.
- Il parser request rifiuta header duplicati non ripetibili come `Content-Length`, `Connection`, `Upgrade` e gli header del handshake WebSocket.
- La concorrenza upload usa backpressure server-side invece di buffering parallelo non limitato.
- La gestione idle dei WebSocket include heartbeat ping/pong e controlli sui buffer pendenti.
### Fixed
- Ridotto il rumore da `Broken pipe` / disconnect sia nelle risposte HTTP sia nell'invio frame WebSocket.
- Corretto il bug del parser di configurazione che leggeva `RequestMaxSize` dalla chiave `Port`.
- Corrette le duplicazioni di header HTTP in risposta e la reason phrase della status line.
- Migliorato il cleanup di file temporanei upload e risorse multipart request-scoped.
### Security
- Header invalidi o abusivi vengono rifiutati prima grazie a limiti piu' rigidi sul parser.
- I body request chunked e le modalita' upload sperimentali rinviate vengono rifiutati invece di entrare in percorsi instabili.
- La validazione MIME multipart puo' rifiutare valori malformati prima dell'esecuzione della route.
### Validation
- I test di regressione coprono framing WebSocket, parsing configurazione, rifiuto header duplicati, parsing multipart classico e MIME invalido.
- I benchmark pesanti 1GB/2GB, 10/50 concorrenti e soak test 1h+ devono ancora essere rieseguiti fuori dalla sandbox del repository dopo questo aggiornamento.
## 0.0.18
Versione precedente.
### Breaking changes
- Completely removed the servlet-style API:
  - `Servlet`
  - `[Binding]`
  - `AssociateFile`
  - inheritance-based routing with overridden `GET()`, `POST()`, etc.
- Examples and the Runner were migrated to controllers or direct routes on `Configuration`.
- The public WebSocket model now remains endpoint-based only through `WebSocketConnection`, `config.WebSocket(...)`, and `[Ws]`.
### Migration notes
- Use `[Controller]` with `[Get]`, `[Post]`, `[Route]`, etc. for structured routes.
- Use `config.Get(...)`, `config.Post(...)`, etc. for minimal routes.
- Use `Response.SendHtmlFile(...)` inside a route instead of `AssociateFile`.
## 0.0.17
Previous version.
### Added
- New modern controller system with attributes:
  - `[Controller("/path")]`
  - `[Get]`, `[Post]`, `[Put]`, `[Delete]`, `[Patch]`, `[Head]`, `[Options]`
  - `[Route("/path", HttpMethod.X)]`
- Support for parameterized routes with `:name` segments.
- `Request` and `Response` injection into controller methods.
- `Request` and `Response` injection into controller fields.
- Support for typed parameters through `[NamedParameter]`.
- Minimal API/Express-style routing through:
  - `config.Get(...)`
  - `config.Post(...)`
  - `config.Put(...)`
  - `config.Delete(...)`
  - `config.Patch(...)`
  - `config.Options(...)`
  - `config.WebSocket(...)`
- New WebSocket model with `WebSocketConnection`.
- WebSocket controller endpoints through `[Ws("/path")]`.
- WebSocket lifecycle:
  - `OnOpen`
  - `OnMessage`
  - `OnClose`
  - `OnError`
- Synchronous/asynchronous WebSocket send for text and binary.
- WebSocket broadcast per endpoint:
  - `Broadcast`
  - `BroadcastAsync`
  - `BroadcastExceptSelf`
  - `BroadcastExceptSelfAsync`
- Header and query string snapshots in WebSocket connections.
- Chunked HTTP streaming:
  - `Response.InitStream(...)`
  - `Response.AddStreamChunk(...)`
  - `Response.EndStream()`
- Examples and stress endpoints for NDJSON streaming.
- Stress tests with realistic endpoints in `Experiments/StressTest`.
### Changed
- `Servlet` is now deprecated with the `[Obsolete]` attribute.
- Modern routing is resolved before static file fallback.
- Minimal API routes are handled uniformly with controller routes.
- The HTTP parser is more defensive against malformed request lines, query strings, headers, cookies, auth, and bodies.
- HTTP headers are handled with a case-insensitive dictionary.
- Parameters and cookies are handled with case-insensitive dictionaries.
- `Response` creates snapshots of global headers/cookies during header generation.
- The server sets receive/send timeouts on accepted sockets.
- The server reads headers until the `\r\n\r\n` delimiter before constructing `Request`.
- The WebSocket runtime uses locks/semaphores for handler registration and frame sending.
- WebSocket connection handling uses concurrent structures.
- TLS/SSL has been consolidated into `SslConfiguration`, with support for both native and experimental HSB handlers.
### Fixed
- Improved resilience against malformed requests.
- Reduced crash risk caused by invalid headers/cookies/formats.
- Improved handling of slow or incomplete connections.
- Improved stability under connection storm scenarios.
- Improved thread safety for WebSocket broadcasting and frame sending.
- Improved security of Basic/Bearer auth parsing.
- Improved socket shutdown handling in TLS, WebSocket, and invalid request paths.
### Security
- Anti-Slowloris hardening through timeouts and header limits.
- Maximum header size limit.
- Maximum request line length limit.
- Maximum number of headers limit.
- Early connection shutdown for requests that do not complete headers.
- Global CORS support.
- IP allowlist/banlist support through the `Filter` module.
- TLS 1.0 and TLS 1.1 deprecated through `DeprecatedTLSVersionException`.
### Performance
- Recently observed tests:
  - around 18k req/s on a minimal endpoint;
  - around 8k req/s on medium-sized JSON;
  - improved concurrency stress stability;
  - improved Slowloris resilience;
  - improved connection storm stability.
- Results are indicative and do not replace reproducible benchmarks with fixed environment, tooling, and configuration.
### Deprecated
- `Servlet` is still available but no longer recommended.
- The legacy servlet-style WebSocket model should be replaced with `WebSocketConnection`.
- Previous documentation based on `ProcessGet()`/`ProcessPOST()` is outdated: the real legacy API used `GET()`, `POST()`, etc.
### Breaking changes
- New controllers do not inherit from `Servlet`.
- New code should use controller attributes instead of `[Binding]`.
- Old servlet-style WebSocket examples no longer represent the preferred model.
- The core project target is `net10.0`; consumers of the library should align SDK/runtime versions.
### Migration notes
#### Servlet -> Controller
Before:
```csharp
[Binding("/hello")]
public class HelloServlet : Servlet
{
    public HelloServlet(Request req, Response res) : base(req, res)
    {
    }
    public override void GET()
    {
        res.Send("hello");
    }
}

After:

[Controller("/hello")]
public class HelloController
{
    [Get("/")]
    private void Get(Response res)
    {
        res.Send("hello");
    }
}

Legacy WebSocket -> WebSocketConnection

Before: WebSocket endpoints modeled as legacy servlet/classes.

After:

config.WebSocket("/ws", socket =>
{
    socket.OnMessage(msg => socket.Send(msg.Text));
});

or:

[Controller("/realtime")]
public class RealtimeController
{
    [Ws("/chat")]
    private void Chat(WebSocketConnection socket)
    {
        socket.OnMessage(msg => socket.BroadcastExceptSelf(msg.Text));
    }
}
```
## 0.0.16

Intermediate release/refactor reconstructed from repository changes.

### Added

* Initial modern routing APIs inspired by minimal APIs/Express.
* Internal Configuration events for route registration.
* Improvements to request-level modules.
* Preparation for the new WebSocket router.

### Changed

* Rationalized route resolution in Server.
* Greater separation between delegate mapping, controllers, and static fallback.
* Improved Request/Response lifecycle.

### Fixed

* Fixes for global header and global cookie handling.
* Fixes for routes and base parameter injection.

0.0.15

Intermediate release/refactor reconstructed from current features.

### Added

* Initial foundations of the attribute-based Controller system.
* Dedicated HTTP attributes for controllers.
* Support for custom routes through [Route].
* Initial OpenAPI integrations through attributes.

### Changed

* Gradual migration from the servlet model to controllers.
* Initial examples in Examples/ControllerExample.

### Deprecated

* Conceptual deprecation of the Servlet model for new projects began.

0.0.14

### Added

* Improvements to the HTTP parser.
* Better handling of body, form data, multipart, and uploads.
* Improvements to the session/cookie lifecycle.

### Changed

* Request parsing became more tolerant of malformed input.
* Infrastructure became more prepared for modern request handlers.

### Fixed

* Fixes for invalid requests.
* Fixes for malformed cookies and abnormal headers.

0.0.13

### Added

* SSL/TLS improvements.
* Extended support for .p12/.pkcs12 certificates.
* Preparation for local certificate debugging.

### Changed

* SslConfiguration became the central point for HTTPS configuration.
* Consolidated HTTP -> HTTPS redirect handling.

### Security

* Obsolete TLS versions considered deprecated.
* Support for revocation checks and client certificate settings.

0.0.12

### Added

* Networking and socket handling refactor.
* Initial structured protections against slow connections.
* Improved server concurrency.

### Changed

* More controlled request reading.
* Preparation for future anti-Slowloris limits.

### Fixed

* Improved stability under load.
* Reduced race conditions in the request/response path.

0.0.11

Release available in Releases/ as HSB_v0.0.11_ALPHA.

### Added

* Initial SSL/TLS support.
* SslConfiguration.
* Dual-port HTTP/HTTPS mode.
* Optional redirect for insecure requests.

### Changed

* TLS integration into the connection accept cycle.

### Known limitations

* The old roadmap indicated the custom TLS implementation was still a work in progress.

0.0.10

### Release available in Releases/ as HSB_v0.0.10.

### Added

* Initial WebSocket support.
* Legacy WebSocket examples.

### Changed

* Extended the server beyond simple HTTP request/response.

Deprecated later

* The original WebSocket model has been replaced by the WebSocketConnection system.

0.0.9

### Added

* Form data.
* File uploads.
* Multipart components.

### Changed

* Request gained broader functionality for body parsing and uploads.

0.0.8

### Added

* HTTP authentication.
* Basic/Bearer auth support and authentication components.
* Authentication examples.

0.0.7

### Changed

* Refactor/cleanup planned in the historical roadmap.

### Notes

* The previous roadmap indicated that this version could potentially be skipped.

0.0.6

### Added

* HTTP session implementation.
* Cookie/session token handling.

0.0.5 / 0.0.5 RC

### Added

* Improved debugging.
* Initial development and diagnostic utilities.

0.0.1 - 0.0.4

### Added

* Initial HTTP server versions.
* Servlet-based routing.
* Initial Request and Response.
* Static files and default pages.
* Base structure of the HSB library.

Versioning roadmap

### Next areas to stabilize

* Controllers as the primary public API surface.
* Complete migration of legacy examples.
* Automated tests for parser, timeouts, WebSocket, and streaming.
* Reproducible benchmarks with scripts and declared environments.
* Consistent manual documentation in Documentation/ aligned with README and VERSIONS.md; docs/ remains generated Doxygen output.
* Compatibility and target framework policies.

### Towards 1.0

Before a 1.0 release, the project should define:

* stable public APIs;
* deprecation policies;
* supported runtime matrix;
* automated test suite;
* reproducible benchmarks;
* complete documentation for controllers, WebSocket, streaming, TLS, and modules.
