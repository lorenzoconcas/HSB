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

## Login con la sessione {#logging-in-with-a-session}

Un'applicazione nel browser di solito fa il login una volta e da lì in poi viene riconosciuta dal suo cookie. Il cookie di sessione fa la
parte del token: non c'è altro da generare né da inviare. Ciò che la sessione deve ricordare è **chi è il visitatore**.

`[RequireAuth]` non guarda le sessioni da solo (`AuthType.Bearer` legge soltanto l'header `Authorization`). Le due cose si collegano con un
[validatore personalizzato](authentication.md#custom-validation), che legge la sessione e restituisce l'identità, oppure `null`:

@sample login-setup

Poi il login salva l'utente, le route protette richiedono `AuthType.Custom`, e il logout chiude la sessione:

@styles login

1. **Login.** Controlla la password, poi chiama `req.RegenerateSession()` e scrivi l'utente nella sessione che restituisce. Il visitatore
   riceve un id nuovo, quindi uno che qualcuno ha imposto o visto prima del login non apre nulla. Gli attributi già presenti, per esempio un
   carrello, vengono mantenuti.
2. **Route protette.** Il validatore viene eseguito a ogni richiesta; `req.GetAuthContext()` dà l'identità che ha restituito. Per i ruoli,
   salvali anch'essi al login e imposta `Roles` sull'`AuthContext`.
3. **Logout.** `req.DestroySession()` toglie la sessione dal server e dice al browser di cancellare il cookie. Una copia del vecchio cookie
   viene rifiutata.

Chiamali entrambi prima di inviare la risposta. Da terminale, `curl` conserva il cookie in un file:

```bash
curl -c jar -H "Content-Type: application/json" -d '{"username":"ada","password":"correct horse"}' http://localhost:8080/account/login
curl -b jar http://localhost:8080/account/me
```

`MyUsers.PasswordIsRight` sta per il tuo archivio utenti: conserva di ogni password un hash con salt e volutamente lento (per esempio PBKDF2
con `Rfc2898DeriveBytes.Pbkdf2`), mai la password, e [limita la frequenza](security.md#rate-limiting) delle richieste alla route di login.

## Esempio: un carrello {#example-a-cart}

@styles cart

## Consigli {#advice}

* Usa le sessioni per piccole cose (un token CSRF, il passo di una procedura guidata). I dati che devono sopravvivere ai riavvii vanno in un database.
* Cambia l'id di sessione quando il visitatore fa il login (`req.RegenerateSession()`), e chiudi la sessione al logout (`req.DestroySession()`).
* Per le API preferisci i [token Bearer](authentication.md) ai cookie; evitano il CSRF e non richiedono memoria sul server.
* Se le tue pagine sono servite solo in HTTPS, termina il TLS in HSB o fai inoltrare lo schema dal proxy, così il cookie riceve `Secure`.
