namespace mRemoteUG.Security;

/// <summary>Derives a 3.0 password slot's wrapping key from the encoded password.</summary>
/// <remarks>
/// A seam for one purpose: a test counts the derivations a file load costs, which ADR-0051 says
/// is one per file. The only implementation is <see cref="Pbkdf2HmacSha512KeyDerivation"/>.
/// </remarks>
internal interface IPasswordKeyDerivation
{
    /// <param name="password">The password as <see cref="FilePasswordEncoding"/> encodes it.</param>
    /// <param name="salt">The slot's salt.</param>
    /// <param name="iterations">The slot's iteration count.</param>
    /// <returns>A 256-bit key.</returns>
    byte[] DeriveKey(byte[] password, byte[] salt, int iterations);
}
