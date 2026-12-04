using HSB;

/*
* This example shows how to serve HTTPS with HSB, using the OpenSSL-generated debug certificate.
* */

var sslConfig = new SslConfiguration
{
    UseDebugCertificate = true, // Uses OpenSSL to generate/load debug cert
    UpgradeUnsecureRequests = false,
    SslPort = 8443
};

Configuration c = new()
{
    Port = 8080,
    SslSettings = sslConfig,
};

Console.WriteLine("Starting server with TLS... (OpenSSL required for cert generation)");
new Server(c).Start();
