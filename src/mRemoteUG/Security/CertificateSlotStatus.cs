namespace mRemoteUG.Security;

/// <summary>Whether a certificate slot's certificate is still current (ADR-0056).</summary>
public enum CertificateSlotStatus
{
    Current,

    /// <summary>Past its end date. The slot still opens the file; a save warns.</summary>
    Expired,

    /// <summary>
    /// Revoked, as far as Windows knows without going online. The slot still opens the file; a
    /// save warns.
    /// </summary>
    Revoked
}
