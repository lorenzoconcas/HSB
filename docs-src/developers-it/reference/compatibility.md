---
title: Compatibilità
section: Reference
order: 40
description: Cosa HSB promette di non rompere dalla 1.0, e come vengono annunciati i cambiamenti.
---

# Compatibilità {#compatibility}

Queste regole valgono dalla 1.0. HSB 0.5 chiude l'API che la 1.0 intende congelare; fino ad allora una release può ancora rompere qualcosa, e
lo dichiara sotto «Breaking changes».

## Versioni {#versions}

HSB segue il versionamento semantico:

| Release | Cosa può contenere |
|---|---|
| Patch (1.0.**1**) | Correzioni |
| Minor (1.**1**.0) | Aggiunte che lasciano funzionante il codice esistente |
| Major (**2**.0.0) | Cambiamenti incompatibili |

## Cosa è coperto {#what-is-covered}

* **L'API pubblica**: i tipi e i membri pubblici e protetti di `HSB.dll`.
* **Le chiavi della configurazione JSON.**

La promessa riguarda la compatibilità del **sorgente**: il codice che compilava con una versione compila, e significa la stessa cosa, con ogni
versione successiva con lo stesso numero major. HSB si usa compilandolo o referenziando la DLL di una release, quindi la compatibilità binaria
non è promessa.

## Rimuovere qualcosa {#removing-something}

Un membro destinato a sparire viene prima marcato `[Obsolete]`, con l'indicazione di cosa usare al suo posto, per almeno una release minor.
Viene rimosso nella release major successiva.

## Cosa non è coperto {#what-is-not-covered}

* Il testo e il formato dei messaggi di log.
* L'aspetto delle pagine integrate (errori, home, elenco file).
* Tutto ciò che è `internal`, e il comportamento che raggiungi tramite reflection.
* L'ordine degli header di risposta.
* I valori predefiniti dei limiti di sicurezza, che possono diventare più severi.

## Correzioni di sicurezza {#security-fixes}

Una correzione di sicurezza può cambiare il comportamento in qualsiasi release, patch compresa. Le novità la elencano sotto **Security** e dicono cosa è cambiato.

## .NET {#net}

Una versione major di HSB ha come destinazione la release LTS di .NET che dichiara. Una release minor può alzarla solo quando la precedente non
è più supportata da Microsoft.

## Come viene controllato {#how-it-is-checked}

Il repository contiene l'elenco dell'API pubblica (`Tests/HSB.Tests/PublicApi.txt`), e un test fallisce quando il codice non corrisponde più.
Ogni aggiunta o rottura compare quindi nella storia come modifica a quel file.
