---
title: Sessioni
section: Guides
order: 110
description: Stato per visitatore tenuto sul server, e com'è fatto il cookie di sessione.
---

# Sessioni {#sessions}

Una sessione conserva valori sul server per un visitatore, identificato dal cookie `hsbst`.

@sample sessions

* **Creata al primo uso.** `req.GetSession()` crea la sessione quando la richiesta non ha un cookie valido, e aggiunge il cookie alla
  risposta. Le richieste che non chiedono mai una sessione non costano nulla e non impostano cookie. Chiamalo **prima** di inviare la risposta.
* **Il cookie** ha un valore casuale di 128 bit, `HttpOnly`, `SameSite=Lax`, `Path=/`, scadenza di un giorno (`config.SessionLifetime`),
  e `Secure` quando la richiesta è arrivata su TLS.
* **Un archivio per server**: un altro `Server` nello stesso processo non vede queste sessioni, a meno che tu non gli assegni lo stesso archivio
  (`second.Sessions = first.Sessions;`). I browser non separano i cookie per porta, quindi due server con archivi separati sullo stesso nome
  host si sostituiscono a vicenda il cookie `hsbst`.
* **Dove vive**: nella memoria del processo. Le sessioni si perdono al riavvio e non sono condivise tra più istanze dietro un load balancer
  (usa le sticky session, oppure tieni lo stato in un database o in un token firmato).
* **Limitata**: si conservano al massimo 100.000 sessioni (`config.Sessions.MaxSessions`). Quelle scadute vengono rimosse automaticamente.
  Quando l'archivio è pieno, un nuovo visitatore riceve una sessione che dura la sola richiesta e nessun cookie.
* `GetAttribute<T>(name)` restituisce `default` per una chiave mancante e `SetAttribute(name, value)` sovrascrive.

## Esempio: un carrello {#example-a-cart}

@styles cart

## Consigli {#advice}

* Usa le sessioni per piccole cose (un token CSRF, il passo di una procedura guidata). I dati che devono sopravvivere ai riavvii vanno in un database.
* Rigenera lo stato dopo il login: salva l'identità in una sessione **nuova**, non riusare mai una che esisteva prima dell'autenticazione.
* Per le API preferisci i [token Bearer](authentication.md) ai cookie; evitano il CSRF e non richiedono memoria sul server.
* Se le tue pagine sono servite solo in HTTPS, termina il TLS in HSB o fai inoltrare lo schema dal proxy, così il cookie riceve `Secure`.
