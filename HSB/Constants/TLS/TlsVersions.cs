namespace HSB.Constants.TLS;

public enum TlsVersion
{
    NotSet = 0x0000,
    [Obsolete("TLS 1.0 is deprecated and should not be used.")]
    Tls10 = 0x0301, 
    [Obsolete("TLS 1.1 is deprecated and should not be used.")]
    Tls11 = 0x0302,
    Tls12 = 0x0303,
    Tls13 = 0x0304
}