# Pubblicare HSB su NuGet

Il pacchetto è pronto ma **non è ancora stato pubblicato**. Una versione pubblicata non si può cancellare né
sostituire: si può solo nascondere dalla ricerca.

## Provare il pacchetto in locale

```bash
dotnet pack HSB/HSB.csproj -c Release -o Temp/packages
```

Produce `HSB.<versione>.nupkg` e il pacchetto dei simboli `.snupkg`. La versione è `<Version>` in `HSB/HSB.csproj`.

## Preparazione, una volta sola

1. Creare l'account su [nuget.org](https://www.nuget.org) e attivare l'autenticazione a due fattori.
2. Controllare che il nome sia libero: <https://www.nuget.org/packages/HSB>. Se non lo è, va cambiato `PackageId` nel
   csproj (per esempio `HSB.Server`).
3. Su nuget.org, in **Trusted Publishing**, aggiungere una policy: proprietario e nome del repository GitHub, workflow
   `publish-nuget.yml`, environment `nuget`.
4. Su GitHub, in *Settings > Environments*, creare l'environment `nuget` (conviene richiedere la propria approvazione).
5. In *Settings > Secrets and variables > Actions > Variables*, creare `NUGET_USER` con il nome utente di nuget.org
   (non l'indirizzo email).

## Pubblicare una versione

1. Impostare `<Version>` e le note in `VERSIONS.md` e `VERSIONS_ita.md`; commit, push, CI verde.
2. Creare e inviare il tag (`v1.0.0-beta.1`).
3. In *Actions > NuGet package > Run workflow*, scegliere **il tag**. Senza la spunta *publish* il workflow esegue i
   test e lascia il pacchetto tra gli artifact; con la spunta lo pubblica.

## Dopo la prima pubblicazione

Aggiornare le frasi che dicono che HSB non è su NuGet: `quickstart.md` e `reference/upgrading.md` in
`docs-src/developers` e `docs-src/developers-it`, poi rigenerare la documentazione. Aggiungere al readme
`dotnet add package HSB --prerelease` (`--prerelease` serve finché è una beta).
