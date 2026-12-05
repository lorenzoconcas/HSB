---
title: Upload
section: Guides
order: 90
description: Ricevere upload multipart/form-data in sicurezza, e i limiti che si applicano.
---

# Upload {#uploads}

Le richieste `multipart/form-data` vengono analizzate per te. Campi e file sono disponibili tramite `req.GetMultiPartFormData()`.

@sample upload

| Membro | |
|---|---|
| `form.GetFiles()` | Le parti che sono file |
| `form.GetParts()` | Tutte le parti, campi compresi |
| `file.FileName` | Il nome **inviato dal client**. Trattalo come testo non fidato |
| `file.ContentType`, `file.Length` | Il tipo dichiarato e la dimensione |
| `file.GetBytes()` | Il contenuto in memoria |
| `file.SaveToDisk(folder)` | Scrive il file in `folder` usando solo l'ultimo segmento del nome del client (`../../x` e percorsi assoluti non possono uscire) |

`SaveToDisk` richiede che la cartella esista. Quando il nome del client è inutilizzabile (vuoto, `..`) viene usato un nome generato `file_<hex>.<ext>`.

## Leggere il body in streaming {#streaming-the-body}

Di norma HSB riceve l'intero body prima di chiamare il tuo codice (i file multipart vanno in file temporanei). Per body grandi o senza una
fine nota, marca la route con `[StreamBody]` e leggi tu `req.BodyStream`:

@sample stream-body

* Middleware, `[RequireAuth]` e gli altri controlli vengono eseguiti **prima** che il body sia ricevuto; a un client che ha inviato
  `Expect: 100-continue` si dice di procedere solo alla tua prima lettura.
* `MaxBytes` è il limite della route; senza, si applica `Http.MaxBodySizeBytes`. Oltre il limite il client riceve `413`.
* Leggi in modo asincrono, una volta sola. Su queste richieste `req.Body` e `req.RawBody` lanciano un'eccezione, e i body multipart arrivano grezzi, non analizzati.
* Un client che si ferma per `Http.BodyReadTimeoutSeconds`, o si disconnette a metà, fa lanciare `IOException` alla lettura. Un body troncato
  non viene mai segnalato come completo. Se lasci passare l'eccezione, HSB risponde con lo stato corrispondente (`408`, `413` o `400`).
* Se rispondi senza aver letto tutto, la risposta viene consegnata e poi la connessione viene chiusa.
* `Upload.MaxConcurrentUploads` e gli altri limiti di `Upload` non si applicano: appartengono all'analisi multipart. Se la route lo richiede,
  limita tu la concorrenza.
* **HTTP/2 e HTTP/3:** anche qui il body è in streaming. Il client riceve nuovo credito di flow control solo man mano che leggi, quindi un
  handler lento rallenta l'upload invece di riempire la memoria. Su HTTP/3 ci pensano le finestre di QUIC; su HTTP/2 vengono bufferizzati al
  massimo `Http2.InitialStreamWindowSizeBytes` per richiesta e `Http2.ConnectionWindowSizeBytes` per connessione. Gli stream di una connessione
  condividono quest'ultima, quindi diversi upload non letti frenano gli altri.

### Esempio: un file inviato come body {#example-a-file-sent-as-the-body}

Il client invia il file stesso (`curl -T photo.jpg http://localhost:8080/incoming/photo.jpg`), senza multipart:

@styles raw-upload

## Limiti {#limits}

| Opzione | Default | Note |
|---|---|---|
| `Http.MaxBodySizeBytes` | 64 MB | **L'intera richiesta.** Un upload più grande viene rifiutato con `413` prima di essere letto |
| `Upload.MaxFileSizeBytes` | 2 GB | Un file |
| `Upload.MaxFormFieldSizeBytes` | 1 MB | Un campo di testo |
| `Upload.MaxParts` | 1000 | Campi più file (`413` oltre) |
| `Upload.MaxConcurrentUploads` | 10 | Quelli in più nello stesso momento ricevono `429` |
| `Upload.TimeoutSeconds` | 300 | |
| `Upload.RejectInvalidMimeType` | true | Rifiuta una parte il cui `Content-Type` dichiarato non è un media type valido |
| `Upload.TempPath` | `./temp` | I dati caricati stanno qui durante la richiesta; i file vengono poi cancellati |

> [!IMPORTANT]
> Per accettare file più grandi di 64 MB alza **entrambi** `Http.MaxBodySizeBytes` e `Upload.MaxFileSizeBytes`.

## Farlo in sicurezza {#doing-it-safely}

* **Non usare mai `FileName` per costruire tu un percorso.** Usa `SaveToDisk`, o genera un tuo nome e conserva l'originale solo come metadato.
* **Controlla il contenuto, non solo l'estensione.** `ContentType` è ciò che il client dichiara.
* **Salva gli upload fuori dalla cartella statica**, altrimenti chiunque può richiedere un file che ha caricato (per esempio un HTML con uno script).
* **Limita chi può caricare**: metti `[RequireAuth]` sulla route e regola `MaxConcurrentUploads` e `MaxBodySizeBytes` in base a disco e memoria.
* **Scansiona o ricodifica** i file che mostrerai ad altri (immagini, documenti).
