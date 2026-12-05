# Revisione dell'API pubblica per la 1.0 (punto 5 della 0.5)

Stato: **approvata e realizzata nella 0.5**, con E5 (invio asincrono) rimandato alla 1.x, i membri di C7 lasciati pubblici e D7
applicato. Differenze rispetto alla proposta: i moduli non sono diventati interni ma sono stati rimossi (passi fissi del server e
middleware con `RequestContext.Handler`); il namespace `HSB.Modules` è `HSB.Auth`; `SslConfiguration.PortMode` è una proprietà ed
`Configuration.WebSocketRouteAdded` non è più pubblico; `Json(string)` resta come errore di compilazione. Quanto segue è il testo
proposto. Inventario ricavato dai tipi esportati da `HSB.dll` al commit
`c64d88a` (86 tipi).

Ogni voce ha un codice, così si può rispondere per gruppi ("A e B sì, C3 no").

## A. Difetti da correggere (consigliati tutti)

| Cod. | Problema | Proposta |
|---|---|---|
| A1 | Il costruttore di `Server` chiama `Environment.Exit` in 5 casi (indirizzo, certificato, endpoint, listener): una libreria chiude il processo di chi la usa | Lanciare eccezioni |
| A2 | HTTP/2: se il server risponde prima della fine del corpo e il client manda poi i *trailer*, il server chiude l'intera connessione con `PROTOCOL_ERROR` (**riprodotto**) | Ignorare i frame in arrivo sugli stream che il server ha azzerato |
| A3 | `Configuration.MaxConnections` non è impostabile da codice e il valore predefinito (100) non ha effetto: il backlog è almeno 8192 | Rimuoverlo; il limite vero è `Http.MaxConcurrentConnections`. Se serve, aggiungere `Http.ListenBacklog` |
| A4 | `GetSharedObject` lancia se il nome non c'è, `AddSharedObject` lancia se c'è già; il dizionario non è protetto da accessi concorrenti | Vedi C6: rendere interni |

## B. Codice morto da rimuovere (consigliato tutto)

| Cod. | Cosa |
|---|---|
| B1 | `Configuration.EmbeddedPaths` (mai letto, documentato "WIP") |
| B2 | `Debugger.UseDebugCertificate`, `Debugger.Port`, `Debugger.Address` (server di debug mai scritto) |
| B3 | `InvalidConfigurationParameterException` (mai lanciata) |
| B4 | `Configuration.RequestMaxSize` e il parametro corrispondente del costruttore lungo: sostituito da `Http.MaxBodySizeBytes`. La chiave JSON resta accettata |
| B5 | `Configuration.HideBrandingOnStartup()` (esiste `HideBranding`), `AddExpressMapping` (esistono `Get`, `Post`, …; da rendere interno), `GetRawArguments()` |
| B6 | Il costruttore di `Configuration` con otto parametri posizionali |

## C. Tipi e membri esposti per sbaglio, da rendere interni

| Cod. | Cosa | Nota |
|---|---|---|
| C1 | I metodi statici `FromJson` / `FromJSON` delle classi di opzioni | Il JSON si carica con `Configuration`. Resta pubblico il costruttore `Configuration(string)` |
| C2 | `Request`: `Dispose`, `ValidRequest`, `IsValidRequest`, `InvalidStatusCode`, `InvalidReason` | Una richiesta non valida non arriva mai a un handler |
| C3 | `Request`: `FullPrint`, `DumpRequest`, `DumpBody`, `GetRawRequestText`, `RawHeaders` | Strumenti di debug. Alternativa: tenere `RawHeaders` |
| C4 | `Terminal`, `BgColor`, `FgColor` | Non riguardano un server web. **Rompe gli esempi**, che usano `Terminal.Info` |
| C5 | `SslConfiguration.TryLoadDebugCertificate`, `GetCertificate`, `IsDebugModeEnabled` | |
| C6 | `Configuration.AddSharedObject`, `GetSharedObject`, `RemoveSharedObject` | Usati solo da OpenAPI |
| C7 | `AuthenticationRequestExtensions.SetAuthContext` e `AuthContextItemKey` | Restano `GetAuthContext` e `TryGetAuthContext`. Alternativa: tenerli per chi scrive un'autenticazione propria in un middleware (**consigliata l'alternativa**) |
| C8 | `FormPart.Build`, costruttori di `FormPart`, `FilePart`, `Form`, `MultiPartFormData` | Li crea il server |
| C9 | `CookieValuesNotSetException`, `InvalidModuleResponseException`, `InvalidHttpCodeException`, `InvalidRedirectRoute`, `DeprecatedTLSVersionException` | Sostituire con `ArgumentException` / `InvalidOperationException` ed eliminare il namespace `HSB.Exceptions` |

## D. Nomi

Rinominare ora è l'ultima occasione. D1 non cambia il codice che usa gli attributi tra parentesi quadre.

| Cod. | Oggi | Proposta |
|---|---|---|
| D1 | Attributi senza suffisso: `Controller`, `Get`, `Ws`, `NamedParameter`, `StreamBody`, `RequireAuth`, `Module`, `ApiTag`, … | Classi `…Attribute`; `[Get]` continua a funzionare |
| D2 | Namespace `HSB.Components.Controller`, che coincide con il nome della classe `Controller` | `HSB.Routing` per gli attributi di rotta, con `StreamBody` e `NamedParameter` |
| D3 | `SSL_PORT_MODE`, `BLOCK_MODE`, `TLSVersion.TLS_1_2`, `HttpProtocol.HTTP1_1`, `CookiePriority.LOW` | `SslPortMode.DualPort`, `BlockMode.AllowList`, `TlsVersion.Tls12`, `HttpProtocol.Http11`, `CookiePriority.Low`. I numeri nei file JSON restano validi |
| D4 | `HSB.OpenApi.models` | `HSB.OpenApi.Models` |
| D5 | `Debugger` (in conflitto con `System.Diagnostics.Debugger`), metodi `ERROR`, `INFO`, … | `Logger` con `Error`, `Warning`, `Info`, `Debug`; proprietà `config.Log` |
| D6 | Campi pubblici modificabili: `Configuration.Address`, `SslConfiguration.PortMode`, `FilePart.FileName`/`ContentType`, `OAuth10Information.*`, `ApiParameter.*`, `Ws.Path`, `Module.priority`/`type`/`info`, `ModuleInfo.*` | Proprietà con nomi in PascalCase |
| D7 | `Configuration.SslSettings`, `GlobalCors`, `OpenApiSettings`, `WebSocketOptions` | `Ssl`, `Cors`, `OpenApi`, `WebSocket…`, coerenti con `Http`, `Upload`, `Security`. Utile ma tocca quasi tutto il codice utente (**da decidere**) |

## E. Forma dell'API

| Cod. | Oggi | Proposta |
|---|---|---|
| E1 | `Response`: `Json` e `SendJson` con quattro firme (`res.Json("testo")` non compila) | Un solo `Json(object, status, options)` e `JsonText(string, status)` |
| E2 | `Response`: `SendCode(int)` e `Send(int)`; `E400`, `E401`, `E404`, `E500` | Tenere `SendCode`; rimuovere gli altri |
| E3 | `Response.Send(byte[], bool)` scrive byte grezzi, senza intestazioni, nonostante il nome | `SendRaw` |
| E4 | `Response.SendFile` con tre significati, più `SendObject` | Tenere file da percorso, byte con tipo MIME, `FilePart`; rimuovere `SendObject` |
| E5 | Invio solo sincrono, tranne lo streaming | Aggiungere `SendAsync`, `JsonAsync`, `SendFileAsync`. È un'aggiunta, quindi **può anche aspettare la 1.x** |
| E6 | `Request.Path` e `Request.Url` identici | Tenere `Path`; `Url` rimosso o segnato `[Obsolete]` |
| E7 | `Request.Headers`, `Parameters` modificabili | `IReadOnlyDictionary` |
| E8 | `Request.GetBasicAuthInformation()` restituisce `Tuple<string,string>` | Tupla con nomi `(string User, string Password)?` |
| E9 | OAuth 1.0 (`GetOAuth1_0Information`, `OAuth10Information`): protocollo obsoleto, HSB non verifica la firma | Rimuovere |
| E10 | `Server.GetConfiguration()` | Proprietà `Configuration` |
| E11 | `SessionManager.CreateSession(uuid, dati)` permette di scegliere l'identificativo (rischio di *session fixation* se usato con un valore del client) | Rendere interno |
| E12 | `Session.ExpirationTime` in tick `long`, `DefaultSessionExpirationTime` in `ulong` | `DateTimeOffset?` e `TimeSpan` |

## F. Decisioni di fondo

| Cod. | Domanda | Consiglio |
|---|---|---|
| F1 | **Moduli** (`[Module]`, `ModuleType`, `EnabledModules`): sistema scoperto per tutto il processo, che si sovrappone ai middleware | Renderlo interno nella 1.0 e documentare i middleware come unico punto di estensione. Si può riaprire in 1.x con un disegno migliore. L'alternativa è tenerlo e pulire i nomi |
| F2 | **Log**: `Debugger` proprio, non collegabile ai sistemi esistenti | Per la 1.0 aggiungere un delegato di destinazione (`config.Log.Sink`); l'integrazione con `Microsoft.Extensions.Logging` richiederebbe una dipendenza, contraria all'obiettivo del progetto |
| F3 | Chiavi delle opzioni OpenAPI e `Cors` come liste modificabili | Lasciare come sono |

## G. Regole di compatibilità dalla 1.0

1. **Versionamento semantico.** Patch: correzioni. Minor: aggiunte compatibili. Major: rotture.
2. **API pubblica** = tipi e membri pubblici di `HSB.dll`, più le chiavi della configurazione JSON.
3. La compatibilità promessa è **sui sorgenti** (compilandolo, con il `.dll` della release o, una volta pubblicato, con il pacchetto NuGet).
4. Un membro da rimuovere viene prima segnato `[Obsolete]` per almeno una minor; la rimozione avviene nella major successiva.
5. **Non coperti:** testi dei log, aspetto delle pagine di errore, tipi interni, ordine delle intestazioni, valori predefiniti dei
   limiti di sicurezza.
6. **Eccezione sicurezza:** una correzione può cambiare un comportamento anche in una patch, con una voce **Security** nelle note.
7. Piattaforma: la major corrente segue la versione LTS di .NET dichiarata; alzarla è consentito in una minor solo se la precedente
   non è più supportata da Microsoft.
8. **Controllo automatico:** un file con l'elenco dell'API pubblica, verificato da un test, così ogni cambiamento è esplicito nella
   revisione.

## Ordine di lavoro proposto

1. A e B (rischio basso).
2. C e F1.
3. D (un solo commit di rinomine, con tabella di migrazione nella guida *upgrading*).
4. E.
5. G: documento delle regole e test sul file dell'API.
6. Punto 6 della 0.5: guide, note di versione, roadmap; poi rilascio 0.5.0.
