namespace mRemoteUG.Security;

/// <summary>How a connections file turns a password into a key.</summary>
public enum KeyDerivationFunction
{
    /// <summary>
    /// 2.9: PBKDF2-HMAC-SHA1 over the low byte of each character of the password, once per
    /// encrypted value (<see cref="KeyDerivation.Pkcs5S2KeyGenerator"/>). The password encoding
    /// is part of it: two passwords that differ only above the low byte derive the same key.
    /// </summary>
    Pbkdf2HmacSha1,

    /// <summary>
    /// 3.0: PBKDF2-HMAC-SHA512 over the password in NFKC, encoded as UTF-8 with a strict encoder
    /// (<see cref="FilePasswordEncoding"/>), once per file, in a password key slot that wraps the
    /// file key (<see cref="ConfVersion30FileCryptography"/>, ADR-0051).
    /// </summary>
    Pbkdf2HmacSha512
}
