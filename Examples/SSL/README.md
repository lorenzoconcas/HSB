# SSL

HTTP and HTTPS side by side, with a certificate made for development.

```bash
dotnet run
curl http://localhost:8080/
curl -k https://localhost:8443/
```

```csharp
var sslConfig = new SslConfiguration
{
    UseDebugCertificate = true,
    UpgradeUnsecureRequests = false,
    SslPort = 8443
};
```

* The debug certificate is created with OpenSSL, which must be installed, and kept in the `HSB` folder of your local
  application data.
* It is self-signed: browsers warn about it and `curl` needs `-k`. Use a real certificate outside development.
* `UpgradeUnsecureRequests = false` leaves plain HTTP working; the default sends it to HTTPS.
