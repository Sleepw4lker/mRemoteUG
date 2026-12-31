using System.Security.Cryptography.X509Certificates;

using mRemoteUG.Security;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

/// <summary>What each kind of key slot needs to open the file (ADR-0057).</summary>
public class KeySlotNeedsTests
{
    [TestCase(KeySlotType.Obfuscated, false)]
    [TestCase(KeySlotType.Password, true)]
    public void ASlotWithoutACertificateNeedsThePasswordOrNothing(KeySlotType type, bool password)
    {
        Assert.That(KeySlotNeeds.Of(type, null), Is.EqualTo(new KeySlotNeeds(password, null)));
    }

    /// <summary>
    /// A certificate slot needs the certificate's private key alone, a certificate+password slot the
    /// password as well. The thumbprint is compared in upper case.
    /// </summary>
    [TestCase(KeySlotType.Certificate, false)]
    [TestCase(KeySlotType.CertificatePassword, true)]
    public void ACertificateSlotNeedsItsCertificateAndOnlyACertificatePasswordSlotThePassword(
        KeySlotType type, bool password)
    {
        using X509Certificate2 certificate = TestCertificates.Rsa();
        var data = new CertificateSlotData(certificate.RawData, CertificateKeyMethod.RsaOaepSha256, [1]);

        var needs = KeySlotNeeds.Of(type, data);

        Assert.That(needs, Is.EqualTo(new KeySlotNeeds(password, certificate.Thumbprint.ToUpperInvariant())));
    }
}
