/*
 * This class contains all parameters needed to configure a SSL connection.
 * */

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using HSB.Constants.TLS;
using HSB.Exceptions;
using HSB.Utils;

namespace HSB;

public enum SslHandler
{
    Native, //DOTNET NATIVE SSL HANDLER
    Hsb
}

public class SslConfiguration
{
    private static readonly string DebugCertFolderPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HSB");

    private static readonly string DebugCertPassword = "HSB_DEV_CERT_PASSWORD";
    private static readonly string DebugCertP12Path = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.p12");
    private static readonly string DebugCertCrtPath = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.crt");
    private static readonly string DebugCertKeyPath = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.key");

    //TODO -> add support for loading certificates from store

    public ushort SslPort = 8443;

    public SSL_PORT_MODE
        PortMode = SSL_PORT_MODE.DUAL_PORT; //by default we use two ports, one for HTTP and one for HTTPS

    public bool UpgradeUnsecureRequests = true;

    public SslHandler SslHandler = SslHandler.Native;

    /// <summary>
    /// The HSB TLS handler (<see cref="SslHandler.Hsb"/>) is a hand-written, experimental TLS 1.2
    /// implementation meant for study and research only. It has not been audited and must not be
    /// used in production. Selecting it requires setting this flag to true explicitly.
    /// </summary>
    public bool AllowExperimentalHsbTls = false;

    private string? CertificatePath;

    /// <summary>
    /// When set, a developer certificate valid only for 1 month and for localhost will be created (if doesn't exist or is expired) and used.
    /// OpenSSL is required to use this feature.
    /// </summary>
    public bool UseDebugCertificate = false;

    [JsonIgnore] private byte[]? CertificateBytes;
    private string? CertificatePassword;
    private List<TLSVersion> TLSVersions;
    public bool CheckCertificateRevocation = true;
    public bool ValidateClientCertificate = true;
    public bool ClientCertificateRequired = false;


    public SslConfiguration()
    {
        TLSVersions = [];
    }

    public SslConfiguration(string certificatePath, string certificatePassword)
    {
        TLSVersions = [];
        CertificatePassword = certificatePassword;
        CertificatePath = certificatePath;
    }

    public SslConfiguration(
        string certificatePath,
        string certificatePassword,
        List<TLSVersion> tlsVersions,
        bool checkCertificateRevocation = true,
        bool validateClientCertificate = false,
        bool clientCertificateRequired = false)
    {
        TLSVersions = tlsVersions;
        CertificatePassword = certificatePassword;
        CertificatePath = certificatePath;
        CheckCertificateRevocation = checkCertificateRevocation;
        ValidateClientCertificate = validateClientCertificate;
        ClientCertificateRequired = clientCertificateRequired;
    }

    public bool IsEnabled() => (CertificatePath != null || CertificateBytes != null) && CertificatePassword != null &&
                               File.Exists(CertificatePath);

    public bool IsDebugModeEnabled() => UseDebugCertificate;


    /// <summary>
    /// Returns a X509Certificate2 object from the certificate path and password.
    /// If a certificate in form of bytes is provided, it will be used instead of the path.
    /// </summary>
    /// <returns></returns>
    public X509Certificate2 GetCertificate()
    {
        return CertificateBytes != null
            ? X509CertificateLoader.LoadPkcs12(CertificateBytes, CertificatePassword)
            : X509CertificateLoader.LoadPkcs12FromFile(CertificatePath!, CertificatePassword);
    }

    /// <summary>
    /// Sets the certificate path
    /// </summary>
    /// <param name="path"></param>
    public void SetCertificate(string path)
    {
        CertificatePath = path;
    }

    /// <summary>
    /// Sets the certificate data
    /// </summary>
    /// <param name="bytes"></param>
    public void SetCertificate(byte[] bytes)
    {
        CertificateBytes = bytes;
    }

    /// <summary>
    /// Sets the certificate password
    /// </summary>
    /// <param name="password"></param>
    public void SetCertificatePassword(string password)
    {
        CertificatePassword = password;
    }

    /// <summary>
    /// Returns the TLS protocols to use in a SSL Stream
    /// </summary>
    /// <returns></returns>
    /// <exception cref="DeprecatedTLSVersionException"></exception>
    internal SslProtocols GetProtocols()
    {
        if (TLSVersions.Count == 0)
        {
            return SslProtocols.None;
        }

        return TLSVersions.Aggregate(SslProtocols.None, (current, version) => current | version switch
        {
            TLSVersion.TLS_1_2 => SslProtocols.Tls12,
            TLSVersion.TLS_1_3 => SslProtocols.Tls13,
            TLSVersion.NOT_SET => SslProtocols.None,
            _ => throw new DeprecatedTLSVersionException(version)
        });
    }

    public static SslConfiguration FromJSON(JsonElement json)
    {
        //IsEnabled 

        var lastProp = "SslPort";
        try
        {
            var sslPort = GenericUtils.Safe(json.GetProperty("SslPort").GetUInt16(), (ushort) 8443);
            lastProp = "PortMode";
            var portMode = (SSL_PORT_MODE) GenericUtils.Safe(json.GetProperty("PortMode").GetInt16(),
                (int) SSL_PORT_MODE.DUAL_PORT);
            lastProp = "upgradeUnsecureRequests";
            var upgradeUnsecureRequests =
                GenericUtils.Safe(json.GetProperty("UpgradeUnsecureRequests").GetBoolean(), true);
            lastProp = "CertificatePath";
            var certificatePath = json.GetProperty("CertificatePath").GetString();
            lastProp = "CertificatePassword";
            var certificatePassword = json.GetProperty("CertificatePassword").GetString();
            lastProp = "CheckCertificateRevocation";
            var checkCertificateRevocation =
                GenericUtils.Safe(json.GetProperty("CheckCertificateRevocation").GetBoolean(), true);
            lastProp = "ValidateClientCertificate";
            var validateClientCertificate =
                GenericUtils.Safe(json.GetProperty("ValidateClientCertificate").GetBoolean(), false);
            lastProp = "ClientCertificateRequired";
            var clientCertificateRequired =
                GenericUtils.Safe(json.GetProperty("ClientCertificateRequired").GetBoolean(), false);
            lastProp = "tlsVersions";
            var tlsVersions = json.GetProperty("TLSVersions").EnumerateArray().Select(x => (TLSVersion) x.GetInt16())
                .ToList();

            return new SslConfiguration()
            {
                PortMode = portMode,
                SslPort = sslPort,
                UpgradeUnsecureRequests = upgradeUnsecureRequests,
                CertificatePath = certificatePath,
                CertificatePassword = certificatePassword,
                TLSVersions = tlsVersions,
                CheckCertificateRevocation = checkCertificateRevocation,
                ValidateClientCertificate = validateClientCertificate,
                ClientCertificateRequired = clientCertificateRequired
            };
        }
        catch (Exception e)
        {
            Terminal.Error("Error while parsing SslSettings property: " + lastProp + " " + e.Message);
            return new SslConfiguration();
        }
    }

    private static bool CheckOpenSslInstalled()
    {
        //check if openssl is installed
        var startInfo = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardError = false,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        //maybe this case can be removed, but needs testing
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            startInfo.FileName = "cmd.exe";
            startInfo.Arguments = $"/C openssl version";
        }
        else
        {
            startInfo.FileName = "openssl";
            startInfo.Arguments = $"version";
        }

        var process = new Process
        {
            StartInfo = startInfo
        };

        try
        {
            process.Start();
            process.WaitForExit();
        }
        catch
        {
            Terminal.Error($"❌ Openssl is not installed (exception), cannot continue", true);
            return false;
        }

        if (process.ExitCode != 0)
        {
            Terminal.Error($"❌ Openssl is not installed, cannot continue ({process.ExitCode})", true);
            return false;
        }

        Terminal.Debug("Openssl is installed", true);

        return true;
    }


    private static bool PrepareFolders()
    {
        //if old certificate exists, delete it
        if (Directory.Exists(DebugCertFolderPath))
        {
            if (File.Exists(DebugCertP12Path))
            {
                File.Delete(DebugCertP12Path);
            }

            if (File.Exists(DebugCertCrtPath))
            {
                File.Delete(DebugCertCrtPath);
            }

            if (File.Exists(DebugCertKeyPath))
            {
                File.Delete(DebugCertKeyPath);
            }
        }
        else //create folder if not exists
        {
            Terminal.Debug("Creating debug certificate folder", true);
            try
            {
                DirectoryInfo dirInfo = Directory.CreateDirectory(DebugCertFolderPath);

                Terminal.Debug($"Debug certificate folder created at {dirInfo.FullName}", true);
            }
            catch (Exception e)
            {
                Terminal.Error($"Cannot create debug certificate folder: {e.Message}", true);
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Creates a developer certificate valid only for 1 month and for localhost.
    /// OpenSSL is required to use this feature.
    /// </summary>
    private static bool CreateDebugCertificate()
    {
        //check prerequisites
        if (!CheckOpenSslInstalled())
        {
            return false;
        }

        //remove old certificates, create folders if needed
        if (!PrepareFolders())
        {
            return false;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "openssl",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        List<string> commands =
        [
            //command 1
            $"req -x509 -newkey rsa:4096 -sha256 -days 30 -nodes -subj \"/CN=localhost/C=US\" " +
            $"-keyout \"{DebugCertKeyPath}\" " +
            $"-out \"{DebugCertCrtPath}\"",
            //command 2
            $"pkcs12 -export " +
            $"-out \"{DebugCertP12Path}\" " +
            $"-inkey \"{DebugCertKeyPath}\" " +
            $"-in \"{DebugCertCrtPath}\" " +
            $"-passout pass:\"{DebugCertPassword}\""
        ];

        Process process;

        foreach (var arg in commands)
        {
            //set the command argument
            startInfo.Arguments = arg;

            process = new()
            {
                StartInfo = startInfo
            };

            process.Start();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                Terminal.Warning($"Openssl error, certificate has not been created", true);
                return false;
            }
        }

        Terminal.Debug($"Debug certificate (OPENSSL) created successfully", true);
        return true;
    }

    public static X509Certificate2? TryLoadDebugCertificate(bool create = true, Configuration? c = null)
    {
        c?.Debug.DEBUG("Loading debug certificate");

        if (!File.Exists(DebugCertP12Path))
        {
            if (create)
            {
                if (!CreateDebugCertificate())
                {
                    c?.Debug.WARNING("Cannot load debug certificate, file not found");
                    return null;
                }
            }
            else
            {
                c?.Debug.WARNING("Cannot load debug certificate, file not found");
                //Terminal.DEBUG("Cannot load debug certificate, file not found");
                return null;
            }
        }

        //workaround  to avoid error if path contains spaces
        //use the new certificate loader as the old method is deprecated
        var cert = X509CertificateLoader.LoadPkcs12FromFile(DebugCertP12Path, DebugCertPassword);
        /*var bytes = File.ReadAllBytes(DEBUG_CERT_P12_PATH);
        cert = new X509Certificate2(bytes, DEBUG_CERT_PASSWORD);*/
        //if expired, delete and create again
        if (cert.NotAfter < DateTime.Now)
        {
            File.Delete(DebugCertP12Path);
            if (!CreateDebugCertificate())
            {
                c?.Debug.DEBUG("Cannot load debug certificate, file not found");
                return null;
            }

            cert = X509CertificateLoader.LoadPkcs12FromFile(DebugCertP12Path, DebugCertPassword);
        }

        c?.Debug.DEBUG("Debug certificate loaded. Remember to trust it in your system!");
        return cert;
    }
}