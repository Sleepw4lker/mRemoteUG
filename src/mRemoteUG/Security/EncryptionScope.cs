namespace mRemoteUG.Security;

/// <summary>What of a connections file is encrypted.</summary>
public enum EncryptionScope
{
    /// <summary>
    /// Each stored password on its own. The other attributes, hostnames included, are plain
    /// text and not authenticated.
    /// </summary>
    PerValue,

    /// <summary>
    /// The whole document, and inside it each stored password on its own as well (nested).
    /// 2.9 already writes it that way, and ADR-0051 keeps the nesting so that a password can be
    /// decrypted when its connection starts rather than with the document (#339).
    /// </summary>
    FullFile
}
