using System.Security.Cryptography;

namespace mRemoteUG.Security;

/// <summary>PBKDF2-HMAC-SHA512 with a 256-bit output, through the platform implementation.</summary>
internal sealed class Pbkdf2HmacSha512KeyDerivation : IPasswordKeyDerivation
{
    public static readonly Pbkdf2HmacSha512KeyDerivation Instance = new();

    private Pbkdf2HmacSha512KeyDerivation()
    {
    }

    public byte[] DeriveKey(byte[] password, byte[] salt, int iterations)
    {
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, 32);
    }
}
