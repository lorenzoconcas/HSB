# Piano: stack TLS di HSB (2.0)

Stato: previsto per la **2.0**. Nessuna fase è iniziata. La 1.0 usa il TLS di .NET (`SslStream`).

## 1. Obiettivo

Sostituire il gestore TLS sperimentale (`SslHandler.Hsb`) con uno stack TLS completo, scritto in HSB, che:

* parli TLS 1.3 e TLS 1.2 (solo ECDHE con cifrari AEAD) lato server;
* supporti ALPN, quindi HTTP/1.1, HTTP/2 e WebSocket;
* offra lo scambio chiavi ibrido post-quantum `X25519MLKEM768` anche dove il sistema operativo non lo ha;
* porti TLS 1.3 su macOS, dove oggi `SslStream` lato server si ferma a TLS 1.2;
* abbia la parte di handshake separata dai record, così da riusarla nel QUIC proprio (2.1).

### Fuori dallo scopo

* TLS lato client (salvo il minimo necessario ai test).
* TLS 1.0 e 1.1, scambio chiavi RSA o DHE a campo finito, cifrari CBC, RC4, 3DES, compressione, rinegoziazione.
* 0-RTT, Encrypted Client Hello, DTLS.
* HTTP/3: continua a usare `System.Net.Quic` fino alla 2.1.

## 2. Punto di partenza

* Il vecchio gestore (`HSB/Constants/TLS/Manual/`, circa 750 righe, rimosso nella 0.5 e disponibile al tag `v0.4.2`): TLS 1.2 con scambio chiavi RSA, MAC dei record non verificato, niente ALPN, I/O
  sincrono avvolto in `Task.Run`. **Va riscritto, non esteso:** TLS 1.3 non ha quasi nulla in comune con questo codice.
* Dalla 0.5 il server distingue solo socket e `SslStream`, in `TransportConnections.cs` e `ResponseTransport.cs`.

## 3. Decisioni

| Tema | Proposta | Motivo |
|---|---|---|
| Logica di protocollo | Scritta in HSB | È l'obiettivo del lavoro |
| AES-GCM, ChaCha20-Poly1305, SHA-2, HMAC, HKDF | `System.Security.Cryptography` | Riscriverli in C# gestito sarebbe più lento e meno sicuro |
| ECDHE P-256 / P-384 | `ECDiffieHellman` di .NET | Disponibile, restituisce il segreto grezzo |
| Firme RSA-PSS ed ECDSA, certificati, catene | `RSA`, `ECDsa`, `X509Certificate2`, `X509Chain` | La chiave privata può stare in un archivio di sistema |
| X25519 | **Scritto in HSB** | Non compare nelle librerie di riferimento di .NET 10 |
| ML-KEM-768 | `MLKem` di .NET se `IsSupported`, altrimenti implementazione propria | Manca su macOS e Ubuntu 24.04 |
| ML-DSA (certificati) | Solo dove la piattaforma lo supporta | Poco urgente; un'implementazione propria non è nel piano |

Disponibilità verificata su macOS 27.2.1 con .NET 10.0.0: AES-GCM sì, ChaCha20-Poly1305 sì, ECDH P-256 con segreto grezzo sì,
ML-KEM no. Linux e Windows vanno ricontrollati nella fase 0.

Nota su ML-KEM: nello scambio ibrido il server esegue solo l'**incapsulamento** sulla chiave pubblica del client. Non serve
decapsulare, quindi non c'è una chiave privata ML-KEM a lungo o breve termine da proteggere. Il segreto prodotto e la casualità usata
restano comunque dati sensibili.

## 4. Architettura

```
HSB/Tls/
  Records/      lettura e scrittura dei record, protezione AEAD, numeri di sequenza, limiti
  Handshake/    macchine a stati TLS 1.3 e 1.2, messaggi ed estensioni
  Crypto/       key schedule, gruppi di scambio chiavi, firme, X25519, ML-KEM
  HsbTlsStream  adattatore Stream asincrono usato dal server
```

* **Handshake senza I/O:** la macchina a stati riceve messaggi e produce messaggi e segreti. I record stanno fuori. QUIC usa gli
  stessi messaggi senza il livello dei record.
* **Un solo tipo di trasporto:** `HsbTlsStream` e `SslStream` sono entrambi `Stream`. Il server smette di distinguere il gestore
  manuale, e ALPN e HTTP/2 funzionano senza codice dedicato.
* **Gruppi e cifrari dietro interfacce**, per aggiungere algoritmi senza toccare l'handshake.
* **Tipi `internal`:** l'API pubblica resta `SslConfiguration`.

## 5. Fasi

Ogni fase termina con CI verde, documentazione aggiornata e il nuovo gestore dichiarato sperimentale, da abilitare esplicitamente.
Il vecchio gestore (`SslHandler.Hsb`) viene rimosso già nella 0.5, quindi l'opzione sarà reintrodotta nella 2.0.

### Fase 0: preparazione

* Unificare i trasporti su `Stream`.
* Reintrodurre la scelta del gestore e la relativa conferma esplicita.
* Banco di prova: `openssl s_client`, `SslStream` come client, `curl`; immagine Docker con OpenSSL 3.5 o successivo.
* Verificare la disponibilità delle primitive su Linux, macOS e Windows.

Finita quando: i test attuali passano con il gestore nativo sul nuovo trasporto unico.

### Fase 1: record e crittografia

* Livello dei record TLS 1.3: frammentazione, riempimento, protezione AEAD, nonce, limiti di dimensione e di utilizzo delle chiavi.
* Key schedule con HKDF e transcript hash.

Finita quando: riproduce byte per byte le tracce di RFC 8448; i test negativi (tag errato, lunghezze fuori limite) producono l'alert
previsto.

### Fase 2: TLS 1.3 essenziale

* `ClientHello`, `ServerHello`, `EncryptedExtensions`, `Certificate`, `CertificateVerify`, `Finished`.
* `TLS_AES_128_GCM_SHA256`, gruppo P-256, firme `rsa_pss_rsae_sha256` ed `ecdsa_secp256r1_sha256`.
* SNI, ALPN, `HelloRetryRequest`, alert, `close_notify`.
* Messaggi di handshake spezzati su più record.

Finita quando: `openssl`, `curl`, `SslStream` (dove il client supporta TLS 1.3), Chrome, Firefox e Safari completano richieste
HTTP/1.1 e HTTP/2.

### Fase 3: TLS 1.3 completo

* X25519 proprio.
* `TLS_AES_256_GCM_SHA384` e `TLS_CHACHA20_POLY1305_SHA256`.
* `KeyUpdate`, più certificati scelti per SNI, certificati client.
* Ripresa di sessione con ticket, solo con nuovo scambio ECDHE (`psk_dhe_ke`), con rotazione delle chiavi dei ticket.

Finita quando: X25519 supera i vettori di RFC 7748 e Wycheproof; la ripresa di sessione funziona con `openssl` e i browser.

### Fase 4: post-quantum

* Gruppo ibrido `X25519MLKEM768`, preferito quando il client lo offre.
* ML-KEM-768 proprio come ripiego, secondo FIPS 203.
* Impostazione per scegliere i gruppi e per richiedere il PQC; log del gruppo negoziato.
* Certificati ML-DSA dove la piattaforma li supporta.

Finita quando: ML-KEM supera i vettori ACVP del NIST e concorda con `MLKem` dove esiste; `openssl s_client -groups X25519MLKEM768`
negozia su Linux e macOS.

### Fase 5: TLS 1.2

* Solo `ECDHE_ECDSA` e `ECDHE_RSA` con AES-GCM e ChaCha20-Poly1305.
* Extended master secret obbligatorio (RFC 7627), `renegotiation_info` senza rinegoziazione, sentinella contro il downgrade nel
  `ServerHello`.

Finita quando: interopera con i client di prova limitati a TLS 1.2 e rifiuta tutto ciò che è fuori elenco.

### Fase 6: irrobustimento

* Fuzzing del parser dei record e dell'handshake.
* `tlsfuzzer`, il runner BoGo di BoringSSL (richiede un piccolo adattatore), `testssl.sh`.
* Limiti contro gli abusi: dimensione del `ClientHello`, timeout dell'handshake, record vuoti, `KeyUpdate` e alert ripetuti,
  concorrenza degli handshake.
* Revisione del tempo costante in X25519 e ML-KEM; confronti a tempo costante; azzeramento dei segreti.
* Benchmark di handshake e throughput rispetto a `SslStream`.

Finita quando: nessun crash o blocco nel fuzzing prolungato; ogni fallimento delle suite è corretto o motivato per iscritto.

### Fase 7: stabilizzazione

* Togliere la conferma esplicita solo se sono rispettati tutti i criteri del punto 6.
* `SslHandler.Native` resta il predefinito; `Hsb` è una scelta esplicita.
* Guida, note di sicurezza e `SECURITY.md` aggiornati.

## 6. Criteri per togliere l'etichetta "sperimentale"

1. Fasi 1-6 completate.
2. Suite di interoperabilità eseguita in CI sui tre sistemi.
3. Nessun problema di sicurezza noto aperto.
4. Revisione esterna del codice crittografico, **oppure** la documentazione dichiara chiaramente che non c'è stata.

## 7. Rischi

| Rischio | Contromisura |
|---|---|
| Errori sottili di protocollo | Suite esterne, test negativi per ogni messaggio |
| Canali laterali: il JIT non garantisce il tempo costante | Codice senza salti dipendenti dai segreti, misure, limite dichiarato |
| Prestazioni peggiori di `SslStream` | Buffer riusati, benchmark in ogni fase |
| Il PQC cambia ancora (bozze IETF) | Gruppi dietro interfaccia; verificare lo stato delle specifiche all'inizio della fase 4 |
| Nessuna revisione indipendente | `Native` predefinito, dichiarazione esplicita |

## 8. Dimensione relativa

| Fase | Peso |
|---|---|
| 0, 1, 5, 7 | medio-piccolo |
| 2, 3, 4, 6 | grande |

La fase 2 è la prima che produce qualcosa di utilizzabile.

## 9. Riferimenti

RFC 8446 (TLS 1.3), RFC 8448 (tracce di esempio), RFC 5246 e 5288 (TLS 1.2 e GCM), RFC 7905 (ChaCha20 in TLS 1.2), RFC 7627
(extended master secret), RFC 5746 (rinegoziazione), RFC 7301 (ALPN), RFC 6066 (SNI), RFC 7748 (X25519), FIPS 203 (ML-KEM),
documento IETF sul gruppo ibrido ECDHE-MLKEM.
