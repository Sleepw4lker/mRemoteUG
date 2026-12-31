namespace mRemoteUG.Security;

/// <summary>
/// A certificate slot's certificate, or its private key, is not in the certificate store: the
/// smartcard or token is not inserted, or the certificate is on another machine.
/// </summary>
public class CertificateNotFoundException : Exception
{
    /// <param name="thumbprint">The certificate's SHA-1 thumbprint.</param>
    /// <param name="subject">The certificate's subject.</param>
    public CertificateNotFoundException(string thumbprint, string subject)
        : base($"The certificate '{subject}' (thumbprint {thumbprint}) or its private key is not in the " +
               "current user's certificate store.")
    {
        Thumbprint = thumbprint;
        Subject = subject;
    }

    public string Thumbprint { get; }

    public string Subject { get; }
}
