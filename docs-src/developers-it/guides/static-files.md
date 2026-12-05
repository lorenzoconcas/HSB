---
title: File statici e compressione
section: Guides
order: 100
description: Servire una cartella di file con validatori di cache, range e compressione facoltativa.
---

# File statici e compressione {#static-files-and-compression}

Imposta `StaticFolderPath` e HSB serve i file che contiene ogni volta che nessuna route corrisponde alla richiesta.

@sample static-files

* `GET /` serve `index.html` della cartella, se esiste (altrimenti la home di HSB).
* Il percorso viene risolto **dentro** la cartella: i segmenti `..` (anche percent-encoded) e i percorsi assoluti sono rifiutati, quindi `/../secret.txt` è un `404`.
* Il content type deriva dall'estensione del file.
* I file e la home rispondono solo a `GET` e `HEAD`; ogni altro metodo riceve un `405` con `Allow: GET, HEAD`, a meno che una route non lo gestisca.
* Un `StaticFolderPath` relativo è relativo alla **directory corrente del processo**, non al tuo eseguibile.
* L'elenco delle cartelle non viene servito, a meno che non sia attivo il file server di sviluppo descritto sotto.

I nomi con spazi o lettere accentate si richiedono percent-encoded, come fanno i browser (`/my%20file.txt`). Un percorso che codifica una
lettera, una cifra, `-._~` o una barra riceve `404`: sarebbe un secondo modo di scrivere lo stesso file, che un controllo su `req.Path` in un
middleware non riconoscerebbe.

## File server di sviluppo {#development-file-server}

`config.ListFiles = true`, o l'argomento da riga di comando `--listFiles`, fa comportare HSB come `python -m http.server`:

* i file vengono serviti da `StaticFolderPath`, o dalla directory corrente se non è impostata;
* una cartella risponde con il suo `index.html` o `index.htm`, e con l'elenco del contenuto se non li ha;
* una cartella richiesta senza barra finale viene reindirizzata a quella con la barra, così i link relativi funzionano;
* le route registrate hanno la precedenza.

> [!WARNING]
> Mostra e serve **ogni** file sotto la cartella, compresi quelli nascosti come `.env`. È uno strumento di sviluppo: non usarlo mai in
> produzione.

## Validatori, richieste condizionali e range {#validators-conditional-requests-and-ranges}

Ogni file inviato da `SendFile` (cartella statica o tuo handler) porta `ETag`, `Last-Modified` e `Accept-Ranges: bytes`, e comprende:

| Header della richiesta | Risposta |
|---|---|
| `If-None-Match`, `If-Modified-Since` | `304 Not Modified`, senza body, quando il client ha già la versione attuale |
| `Range: bytes=0-99`, `bytes=100-`, `bytes=-500` | `206 Partial Content` con `Content-Range` (spostarsi in un video, riprendere un download) |
| Un range fuori dal file | `416 Range Not Satisfiable` con `Content-Range: bytes */size` |
| `If-Range` | Il range si applica solo se il validatore corrisponde ancora |

Più range nello stesso header vengono ignorati (si invia l'intero file), cosa che la specifica HTTP consente.

`StaticCacheControl` aggiunge un valore `Cache-Control` a queste risposte. Un buon punto di partenza è `public, max-age=3600` per risorse con
nomi versionati, oppure `no-cache` per obbligare i browser a rivalidare (economico grazie all'`ETag`).

## Compressione {#compression}

Disattivata di default. Quando è attiva, i body di almeno `MinSizeBytes` (1 KB) con un tipo testuale (`text/*`, JSON, JavaScript, XML, SVG, NDJSON)
vengono compressi con Brotli o gzip, secondo la preferenza del client in `Accept-Encoding`:

```csharp
config.Compression.Enabled = true;
```

* Le risposte comprimibili portano `Vary: Accept-Encoding`; i file statici hanno un `ETag` distinto per codifica (`"...-br"`, `"...-gzip"`).
* I file statici più grandi di `MaxStaticFileBytes` (1 MB), i range, gli stream e i body che non si riducono vengono inviati così come sono.
* La compressione costa CPU. Per le risorse statiche di solito è meglio lasciarla a una CDN o a un reverse proxy, o distribuire file già compressi.

> [!WARNING]
> **BREACH.** Comprimere una pagina che contiene sia un segreto (token CSRF, dati di sessione) sia testo che l'attaccante può influenzare
> permette di ricavare il segreto dalla dimensione compressa. Usa la compressione per contenuti pubblici, o tieni i segreti fuori dalle risposte compresse.

## Risorse incorporate {#embedded-resources}

Con `ServeEmbeddedResource` e un `EmbeddedResourcePrefix`, i file incorporati nel tuo assembly vengono serviti come ultima risorsa prima del `404`.
È così che un'applicazione a file singolo può portare con sé la propria interfaccia web.
