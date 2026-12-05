// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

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
using HSB.Utils;

namespace HSB;

public class SslConfiguration
{
    private static readonly string DebugCertFolderPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HSB");

    private static readonly string DebugCertPassword = "HSB_DEV_CERT_PASSWORD";
    private static readonly string DebugCertP12Path = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.p12");
    private static readonly string DebugCertCrtPath = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.crt");
    private static readonly string DebugCertKeyPath = Path.Combine(DebugCertFolderPath, "HSB_DEV_CERT.key");

    //TODO -> add support for loading certificates from store

    /// <summary>Port for HTTPS when PortMode is DualPort.</summary>
    public ushort SslPort { get; set; } = 8443;

    /// <summary>DualPort: HTTP on Port and HTTPS on SslPort. SinglePort: HTTPS only, on Port.</summary>
    public SslPortMode PortMode { get; set; } = SslPortMode.DualPort;

    /// <summary>Redirect plain HTTP requests to the HTTPS address.</summary>
    public bool UpgradeUnsecureRequests { get; set; } = true;

    private string? CertificatePath;

    /// <summary>
    /// When set, a developer certificate valid only for 1 month and for localhost will be created (if doesn't exist or is expired) and used.
    /// OpenSSL is required to use this feature.
    /// </summary>
    public bool UseDebugCertificate { get; set; } = false;

    [JsonIgnore] private byte[]? CertificateBytes;
    private string? CertificatePassword;
    private List<TlsVersion> TlsVersions;
    /// <summary>Check whether the certificate has been revoked.</summary>
    public bool CheckCertificateRevocation { get; set; } = true;
    /// <summary>Validate the certificate a client presents.</summary>
    public bool ValidateClientCertificate { get; set; } = true;
    /// <summary>Require clients to present a certificate.</summary>
    public bool ClientCertificateRequired { get; set; } = false;


    public SslConfiguration()
    {
        TlsVersions = [];
    }

    public SslConfiguration(string certificatePath, string certificatePassword)
    {
        TlsVersions = [];
        CertificatePassword = certificatePassword;
        CertificatePath = certificatePath;
    }

    public SslConfiguration(
        string certificatePath,
        string certificatePassword,
        List<TlsVersion> tlsVersions,
        bool checkCertificateRevocation = true,
        bool validateClientCertificate = false,
        bool clientCertificateRequired = false)
    {
        TlsVersions = tlsVersions;
        CertificatePassword = certificatePassword;
        CertificatePath = certificatePath;
        CheckCertificateRevocation = checkCertificateRevocation;
        ValidateClientCertificate = validateClientCertificate;
        ClientCertificateRequired = clientCertificateRequired;
    }

    public bool IsEnabled() => (CertificatePath != null || CertificateBytes != null) && CertificatePassword != null &&
                               File.Exists(CertificatePath);

    internal bool IsDebugModeEnabled() => UseDebugCertificate;


    // On macOS msquic can only use a private key that can be exported: without this every HTTP/3 handshake fails.
    private static X509KeyStorageFlags KeyStorageFlags =>
        OperatingSystem.IsMacOS() ? X509KeyStorageFlags.Exportable : X509KeyStorageFlags.DefaultKeySet;

    /// <summary>
    /// Returns a X509Certificate2 object from the certificate path and password.
    /// If a certificate in form of bytes is provided, it will be used instead of the path.
    /// </summary>
    /// <returns></returns>
    internal X509Certificate2 GetCertificate()
    {
        return CertificateBytes != null
            ? X509CertificateLoader.LoadPkcs12(CertificateBytes, CertificatePassword, KeyStorageFlags)
            : X509CertificateLoader.LoadPkcs12FromFile(CertificatePath!, CertificatePassword, KeyStorageFlags);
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
    /// <exception cref="NotSupportedException"></exception>
    internal SslProtocols GetProtocols()
    {
        if (TlsVersions.Count == 0)
        {
            return SslProtocols.None;
        }

        return TlsVersions.Aggregate(SslProtocols.None, (current, version) => current | version switch
        {
            TlsVersion.Tls12 => SslProtocols.Tls12,
            TlsVersion.Tls13 => SslProtocols.Tls13,
            TlsVersion.NotSet => SslProtocols.None,
            _ => throw new NotSupportedException($"TLS version {version} is not supported: use TLS 1.2 or 1.3")
        });
    }

    internal static SslConfiguration FromJSON(JsonElement json)
    {
        // Every key is optional (the defaults of a new SslConfiguration apply) and matched ignoring case.
        var lastProp = "";
        try
        {
            var result = new SslConfiguration();

            bool Has(string name, out JsonElement value)
            {
                lastProp = name;
                return JsonUtils.Find(json, name, out value) && value.ValueKind != JsonValueKind.Null;
            }

            if (Has("SslPort", out var v)) result.SslPort = v.GetUInt16();
            if (Has("PortMode", out v)) result.PortMode = (SslPortMode) v.GetInt16();
            if (Has("UpgradeUnsecureRequests", out v)) result.UpgradeUnsecureRequests = v.GetBoolean();
            if (Has("UseDebugCertificate", out v)) result.UseDebugCertificate = v.GetBoolean();
            if (Has("CertificatePath", out v)) result.CertificatePath = v.GetString();
            if (Has("CertificatePassword", out v)) result.CertificatePassword = v.GetString();
            if (Has("CheckCertificateRevocation", out v)) result.CheckCertificateRevocation = v.GetBoolean();
            if (Has("ValidateClientCertificate", out v)) result.ValidateClientCertificate = v.GetBoolean();
            if (Has("ClientCertificateRequired", out v)) result.ClientCertificateRequired = v.GetBoolean();
            if (Has("TlsVersions", out v)) result.TlsVersions = v.EnumerateArray().Select(x => (TlsVersion) x.GetInt16()).ToList();

            return result;
        }
        catch (Exception e)
        {
            throw new InvalidDataException($"Cannot parse Ssl (last property read: {lastProp}): {e.Message}", e);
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

        int exitCode;
        try
        {
            exitCode = RunTool(startInfo, TimeSpan.FromSeconds(30));
        }
        catch
        {
            Terminal.Error($"❌ Openssl is not installed (exception), cannot continue", true);
            return false;
        }

        if (exitCode != 0)
        {
            Terminal.Error($"❌ Openssl is not installed, cannot continue ({exitCode})", true);
            return false;
        }

        Terminal.Debug("Openssl is installed", true);

        return true;
    }


    /// <summary>
    /// Runs an external program and returns its exit code, or -1 if it was stopped because it took longer than
    /// <paramref name="timeout"/>. Redirected output is read while the program runs: a program that fills an unread pipe
    /// waits for the reader forever.
    /// </summary>
    internal static int RunTool(ProcessStartInfo startInfo, TimeSpan timeout)
    {
        using var process = new Process {StartInfo = startInfo};
        process.Start();
        if (startInfo.RedirectStandardOutput)
        {
            _ = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        }

        if (startInfo.RedirectStandardError)
        {
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        }

        if (process.WaitForExit(timeout))
        {
            return process.ExitCode;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // it ended in the meantime
        }

        return -1;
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

        foreach (var arg in commands)
        {
            //set the command argument
            startInfo.Arguments = arg;

            if (RunTool(startInfo, TimeSpan.FromMinutes(2)) != 0)
            {
                Terminal.Warning($"Openssl error, certificate has not been created", true);
                return false;
            }
        }

        Terminal.Debug($"Debug certificate (OPENSSL) created successfully", true);
        return true;
    }

    internal static X509Certificate2? TryLoadDebugCertificate(bool create = true, Configuration? c = null)
    {
        // One at a time: creating the certificate rewrites the files another server may be about to read.
        lock (DebugCertificateLock)
        {
            return LoadOrCreateDebugCertificate(create, c);
        }
    }

    private static readonly object DebugCertificateLock = new();

    private static X509Certificate2? LoadOrCreateDebugCertificate(bool create, Configuration? c)
    {
        c?.Log.Debug("Loading debug certificate");

        if (!File.Exists(DebugCertP12Path))
        {
            if (create)
            {
                if (!CreateDebugCertificate())
                {
                    c?.Log.Warning("Cannot load debug certificate, file not found");
                    return null;
                }
            }
            else
            {
                c?.Log.Warning("Cannot load debug certificate, file not found");
                //Terminal.DEBUG("Cannot load debug certificate, file not found");
                return null;
            }
        }

        //workaround  to avoid error if path contains spaces
        //use the new certificate loader as the old method is deprecated
        var cert = X509CertificateLoader.LoadPkcs12FromFile(DebugCertP12Path, DebugCertPassword, KeyStorageFlags);
        /*var bytes = File.ReadAllBytes(DEBUG_CERT_P12_PATH);
        cert = new X509Certificate2(bytes, DEBUG_CERT_PASSWORD);*/
        //if expired, delete and create again
        if (cert.NotAfter < DateTime.Now)
        {
            File.Delete(DebugCertP12Path);
            if (!CreateDebugCertificate())
            {
                c?.Log.Debug("Cannot load debug certificate, file not found");
                return null;
            }

            cert = X509CertificateLoader.LoadPkcs12FromFile(DebugCertP12Path, DebugCertPassword, KeyStorageFlags);
        }

        c?.Log.Debug("Debug certificate loaded. Remember to trust it in your system!");
        return cert;
    }
}