using mRemoteUG.Security;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

/// <summary>The slot type names a 3.0 file declares (ADR-0051).</summary>
public class KeySlotTypesTests
{
    [TestCase("password", KeySlotType.Password)]
    [TestCase("obfuscated", KeySlotType.Obfuscated)]
    [TestCase("certificate", KeySlotType.Certificate)]
    [TestCase("certificate+password", KeySlotType.CertificatePassword)]
    public void AKnownSlotTypeIsRead(string declared, KeySlotType expected)
    {
        Assert.That(KeySlotTypes.Parse(declared), Is.EqualTo(expected));
    }

    [TestCase(KeySlotType.Password, "password")]
    [TestCase(KeySlotType.Obfuscated, "obfuscated")]
    [TestCase(KeySlotType.Certificate, "certificate")]
    [TestCase(KeySlotType.CertificatePassword, "certificate+password")]
    public void ASlotTypeIsWrittenByItsName(KeySlotType type, string expected)
    {
        Assert.That(KeySlotTypes.NameOf(type), Is.EqualTo(expected));
    }

    /// <summary>
    /// The ML-KEM slot is reserved by name: a file that has one is refused saying the slot type is
    /// not supported yet, not that it is unknown, and never as a wrong password.
    /// </summary>
    [TestCase("mlkem-hybrid")]
    public void AReservedSlotTypeIsRefusedByName(string declared)
    {
        UnknownEncryptionNameException? refused = Assert.Throws<UnknownEncryptionNameException>(
            () => KeySlotTypes.Parse(declared));

        Assert.Multiple(() =>
        {
            Assert.That(refused?.DeclaredName, Is.EqualTo(declared));
            Assert.That(refused?.Message, Does.Contain($"'{declared}'").And.Contain("not supported yet"));
        });
    }

    [TestCase("dpapi")]
    [TestCase("Password ")]
    [TestCase("0")]
    [TestCase("")]
    public void AnUnknownSlotTypeIsRefusedByName(string declared)
    {
        UnknownEncryptionNameException? refused = Assert.Throws<UnknownEncryptionNameException>(
            () => KeySlotTypes.Parse(declared));

        Assert.Multiple(() =>
        {
            Assert.That(refused?.AttributeName, Is.EqualTo("KeySlot Type"));
            Assert.That(refused?.DeclaredName, Is.EqualTo(declared));
        });
    }
}
