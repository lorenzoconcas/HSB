using System.Security.Cryptography;

namespace FileDrop.Users;

/// <summary>Passwords are never stored: only a random salt and a deliberately slow hash.</summary>
public static class Passwords
{
    private const int Iterations = 600_000;
    private const int HashLength = 32;

    public static (byte[] Hash, byte[] Salt) Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return (Derive(password, salt), salt);
    }

    public static bool Matches(string password, byte[] hash, byte[] salt) =>
        // compared in constant time: how long it takes says nothing about how much was right
        CryptographicOperations.FixedTimeEquals(Derive(password, salt), hash);

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashLength);
}
