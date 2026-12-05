---
title: TLS e HTTPS
section: Guides
order: 150
description: Servire HTTPS con un certificato, reindirizzare HTTP, e cosa aspettarsi dalla crittografia post-quantum.
---

# TLS e HTTPS {#tls-and-https}

HSB può servire HTTPS da sé, usando l'implementazione TLS di .NET, oppure puoi terminare il TLS in un reverse proxy.

@sample tls

| Impostazione | Significato |
|---|---|
| `new SslConfiguration(path, password)` | Un certificato `.p12` / `.pkcs12` con la sua chiave privata |
| `PortMode` | `DualPort`: HTTP su `Port` e HTTPS su `SslPort`. `SinglePort`: solo HTTPS su `Port` |
| `UpgradeUnsecureRequests` | Le richieste HTTP in chiaro ricevono un redirect all'indirizzo HTTPS |
| il costruttore `SslConfiguration(path, password, tlsVersions, ...)` | Le versioni di protocollo da accettare; TLS 1.0 e 1.1 sono rifiutate |
| `UseDebugCertificate` | Crea con OpenSSL un certificato autofirmato per `localhost`, solo per lo sviluppo |

Con un certificato devi comunque decidere dove avviene il rinnovo. Il `.p12` viene caricato all'avvio del server: dopo il rinnovo riavvia (o
`Stop()` e crea un nuovo server).

## Crittografia post-quantum {#post-quantum-cryptography}

HSB non ha codice post-quantum proprio. Il TLS è fatto da .NET sulla libreria del sistema operativo, quindi HSB negozia algoritmi post-quantum
dove la piattaforma lo fa, senza modifiche alla tua applicazione.

| Piattaforma provata con HSB 0.4.1 su TCP | Scambio chiavi `X25519MLKEM768` | Certificato ML-DSA-65 |
|---|---|---|
| Ubuntu 26.04, OpenSSL 3.5.5, .NET 10.0.15 | Negoziato (TLS 1.3) | Funziona |
| Ubuntu 24.04, OpenSSL 3.0.13, .NET 10.0.15 | Non disponibile | Il certificato non si carica |
| macOS 27.2.1, .NET 10.0.0 | Non disponibile: il server si ferma a TLS 1.2 | Il certificato non si carica |

Windows non è stato provato, e nemmeno lo scambio chiavi post-quantum su HTTP/3 (dipende dalla libreria TLS usata da msquic).

* **Lo scambio chiavi viene prima.** Il traffico registrato oggi potrebbe essere decifrato in futuro da un computer quantistico; il gruppo ibrido
  `X25519MLKEM768` risponde a questo. Su Linux usa OpenSSL 3.5 o successivo, oppure termina il TLS in un reverse proxy che supporta il gruppo.
* **I certificati sono meno urgenti.** Verifica che i tuoi client e la tua autorità di certificazione accettino ML-DSA prima di usarlo su un sito pubblico.
* **HSB non può imporlo.** Non c'è un'impostazione che scelga i gruppi di scambio chiavi: un client che offre solo gruppi classici viene comunque accettato.
* Per controllare un server (il client richiede OpenSSL 3.5 o successivo):
  `openssl s_client -connect example.com:443 -tls1_3 -groups X25519MLKEM768 -brief`
* `System.Security.Cryptography.MLKem.IsSupported` dice se la piattaforma su cui gira .NET offre ML-KEM.

## Uno stack TLS proprio {#a-tls-stack-of-its-own}

HSB usa il TLS di .NET. L'handler sperimentale offerto dalle versioni precedenti (`SslHandler.Hsb`) è stato rimosso nella 0.5;
un'implementazione completa di proprietà del framework è prevista per la 2.0.

## Raccomandazioni {#recommendations}

* Per un servizio pubblico, metti HSB dietro un reverse proxy (nginx, Caddy, un load balancer cloud) che gestisca certificati, rinnovo e
  impostazioni TLS, e parla HTTP in chiaro con HSB su un'interfaccia privata. Vedi [Hosting](hosting.md).
* Se è HSB a terminare il TLS, lascia attivo `UpgradeUnsecureRequests` e aggiungi l'[header HSTS](security.md#hsts).
* HTTP/2 ([HTTP/2](http2.md)) e HTTP/3 ([HTTP/3](http3.md)) sono disponibili su TLS.
