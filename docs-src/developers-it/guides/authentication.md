---
title: Autenticazione e autorizzazione
section: Guides
order: 120
description: Proteggi route ed endpoint WebSocket con token bearer, chiavi API, credenziali basic o un tuo controllo, e limitali per ruolo.
---

# Autenticazione e autorizzazione {#authentication-and-authorization}

`[RequireAuth]` su un metodo di controller fa controllare a HSB la richiesta prima che parta il tuo codice. Una richiesta senza credenziali
valide riceve `401 Unauthorized` (con una challenge `WWW-Authenticate`); un chiamante valido senza il ruolo richiesto riceve `403 Forbidden`.

## 1. Registrare le identità {#register-identities}

@sample auth-setup

`config.Authentication` contiene le impostazioni e `config.Credentials` le identità. Per registrarne o revocarne una mentre il server è in
esecuzione (per esempio da un endpoint di login) usa `req.Credentials`.

| Schema | Credenziale inviata dal client | Attivo di default |
|---|---|---|
| Bearer | `Authorization: Bearer <token>` | sì |
| Basic | `Authorization: Basic <base64(utente:password)>` | no (`EnableBasic`) |
| Chiave API | `X-API-KEY: <chiave>` (il nome dell'header è configurabile) | no (`EnableApiKey`) |
| Personalizzato | ciò che legge il tuo validatore | no (`EnableCustom`) |

Un'identità è un nome più ruoli ed eventuali claim: `AddBearerToken(token, username, roles, claims)`, `AddApiKey(...)`, `AddBasicUser(user, password, roles)`.

### Durata dei token {#token-lifetime}

Un token Bearer è accettato per **24 ore** da quando viene registrato; poi il client riceve `401` e deve rifare il login.

| Per ottenere | Scrivi |
|---|---|
| Un'altra durata predefinita per il server | `config.Credentials.BearerTokenLifetime = TimeSpan.FromHours(1)` |
| La durata di un singolo token | `AddBearerToken(token, username, roles, lifetime: TimeSpan.FromMinutes(15))` |
| Un token che non scade mai | `lifetime: Timeout.InfiniteTimeSpan` |

* Il periodo parte dalla registrazione e non si allunga con l'uso. Registrare di nuovo il token ne apre uno nuovo.
* `req.GetAuthContext()!.ExpiresAt` dice fino a quando il token del chiamante è accettato.
* `RemoveBearerToken` revoca subito un token, per esempio al logout.
* Un WebSocket è controllato all'handshake: una connessione già aperta non viene chiusa quando il token scade.
* Chiavi API e utenti Basic non scadono; rimuovili quando devono smettere di funzionare.

## 2. Proteggere le route {#protect-routes}

@sample auth-controller

* `AuthType` è un insieme di flag: `AuthType.Bearer | AuthType.ApiKey` accetta l'uno o l'altro.
* `Roles = [...]` significa *uno qualsiasi di questi ruoli*.
* `req.GetAuthContext()` restituisce il chiamante (`Username`, `Roles`, `Claims`, `AuthType`).
* Le minimal routes si proteggono con lo stesso attributo, scritto sulla lambda:

@sample auth-minimal

* `[RequireAuth]` su un metodo `[Ws]` protegge anche l'handshake WebSocket ([WebSocket](websockets.md)).

## Il chiamante e i suoi ruoli {#the-caller-and-its-roles}

Senza un token valido queste route rispondono `401`; la seconda risponde anche `403` a un chiamante che non è `admin`:

@styles roles

## Validazione personalizzata {#custom-validation}

Quando le credenziali non rientrano negli schemi integrati (un JWT firmato, una ricerca in sessione, un controllo mutual-TLS) fornisci un
validatore. Restituisce l'identità del chiamante, oppure `null` per rifiutare:

@sample auth-custom

Per riconoscere dal cookie di sessione un visitatore che ha fatto il login da una pagina web, vedi
[Login con la sessione](sessions.md#logging-in-with-a-session).

Metti `AuthType.Custom` nel `[RequireAuth]` delle route che lo accettano. HSB non ha una validazione JWT integrata: verifica firma, scadenza e
audience con una libreria mantenuta, dentro il tuo validatore.

## Cose da sapere {#things-to-know}

> [!IMPORTANT]
> Impostazioni e identità appartengono a una `Configuration`, quindi due server nello stesso processo non accettano i token l'uno dell'altro.
> Per condividerli, dillo: `second.Credentials = first.Credentials;`.

* Token, chiavi API e password stanno in memoria, in chiaro. Caricali all'avvio da un archivio di segreti; non scriverli nel codice.
* Il confronto delle password Basic è a tempo costante. **Non c'è blocco** dopo i tentativi falliti: attiva il
  [rate limiting](security.md#rate-limiting) per le route di login.
* Invia sempre le credenziali in HTTPS (termina il TLS in HSB, o in un proxy sotto il tuo controllo).
* Genera i token con una sorgente crittograficamente sicura: `Convert.ToHexString(RandomNumberGenerator.GetBytes(32))`.
