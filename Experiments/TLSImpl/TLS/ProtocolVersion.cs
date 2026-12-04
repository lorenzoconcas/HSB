using HSB.TLS.Constants;
namespace HSB.TLS;
public class ProtocolVersion
{
    readonly TlsVersion version;

    public ProtocolVersion(byte[] clientHello)
    {
        version = (TlsVersion)Utils.BytesToUShort(clientHello);
    }
    public ProtocolVersion(TlsVersion tlsVersion)
    {
        version = tlsVersion;
    }

    /// <summary>
    /// Returns the TLS version as human readable string
    /// </summary>
    /// <returns></returns>
    public override string ToString() => version switch
    {
        TlsVersion.Tls10 => "1.0",
        TlsVersion.Tls11 => "1.1",
        TlsVersion.Tls12 => "1.2",
        TlsVersion.Tls13 => "1.3",
        _ => "Unknown",
    };

    /// <summary>
    /// Returns the TLS version as integer values (major, minor)
    /// </summary>
    /// <returns></returns>
    public uint[] GetVersion()
    {
        return [(uint)version >> 8, (uint)version & 0xFF];
    }
}