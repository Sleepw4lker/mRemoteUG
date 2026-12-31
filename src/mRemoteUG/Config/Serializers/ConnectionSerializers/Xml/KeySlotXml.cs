using System.Globalization;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

using mRemoteUG.Security;

namespace mRemoteUG.Config.Serializers.Xml;

/// <summary>
/// A 3.0 key slot as an element of the root, before the connections or the encrypted document:
/// <c>&lt;KeySlot Type="password" Kdf="Pbkdf2HmacSha512" Iterations="210000" Salt="…" WrappedKey="…" /&gt;</c>,
/// or <c>&lt;KeySlot Type="obfuscated" WrappedKey="…" /&gt;</c>, or a certificate slot (ADR-0056):
/// <c>&lt;KeySlot Type="certificate" Method="RSA-OAEP-SHA256" Thumbprint="…" Subject="…" Certificate="…"
/// KeyExchange="…" WrappedKey="…" /&gt;</c>, with <c>Kdf</c>, <c>Iterations</c> and <c>Salt</c> as well
/// for <c>certificate+password</c>. Binary fields are base64.
/// </summary>
internal static class KeySlotXml
{
    public const string ElementName = "KeySlot";

    public static XElement Serialize(KeySlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var element = new XElement(XName.Get(ElementName, ""));
        element.Add(new XAttribute("Type", KeySlotTypes.NameOf(slot.Type)));
        if (slot.NeedsCertificate)
        {
            // Not null: a certificate slot always carries its certificate.
            CertificateSlotData certificate = slot.Certificate!;
            element.Add(new XAttribute("Method", CertificateKeyMethods.NameOf(certificate.Method)));
            element.Add(new XAttribute("Thumbprint", certificate.Thumbprint));
            element.Add(new XAttribute("Subject", certificate.Subject));
            element.Add(new XAttribute("Certificate", Convert.ToBase64String(certificate.Certificate)));
            element.Add(new XAttribute("KeyExchange", Convert.ToBase64String(certificate.KeyExchange)));
        }

        if (slot.NeedsPassword)
        {
            element.Add(new XAttribute("Kdf", slot.Kdf.ToString()!));
            element.Add(new XAttribute("Iterations", slot.Iterations.ToString(CultureInfo.InvariantCulture)));
            element.Add(new XAttribute("Salt", Convert.ToBase64String(slot.Salt)));
        }

        element.Add(new XAttribute("WrappedKey", Convert.ToBase64String(slot.WrappedKey)));
        return element;
    }

    /// <summary>The slot as the file declares it, refused when it is outside what this build reads.</summary>
    /// <exception cref="UnknownEncryptionNameException">An unknown or reserved slot type or KDF name.</exception>
    /// <exception cref="InvalidDataException">A missing or malformed parameter, or a KDF 3.0 does not use.</exception>
    public static KeySlot Parse(XmlElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        KeySlotType type = KeySlotTypes.Parse(element.GetAttribute("Type"));
        byte[] wrappedKey = ReadBase64(element, "WrappedKey");
        if (type == KeySlotType.Obfuscated)
        {
            return new KeySlot(type, null, 0, [], wrappedKey);
        }

        CertificateSlotData? certificate = type is KeySlotType.Certificate or KeySlotType.CertificatePassword
            ? ParseCertificate(element)
            : null;
        if (type == KeySlotType.Certificate)
        {
            return new KeySlot(type, null, 0, [], wrappedKey) { Certificate = certificate };
        }

        string kdfName = element.GetAttribute("Kdf");
        KeyDerivationFunction kdf = EncryptionNames.Parse<KeyDerivationFunction>("Kdf", kdfName);
        if (kdf != KeyDerivationFunction.Pbkdf2HmacSha512)
        {
            throw new InvalidDataException(
                $"The connections file has a key slot with Kdf '{kdfName}', which format 3.0 does not use.");
        }

        int iterations = ConfVersion30Iterations.ParseFromSlot(
            element.HasAttribute("Iterations") ? element.GetAttribute("Iterations") : null);
        byte[] salt = ReadBase64(element, "Salt");
        if (salt.Length < ConfVersion30FileCryptography.SaltBytes)
        {
            throw new InvalidDataException(
                $"The connections file has a password key slot with a {salt.Length}-byte salt; " +
                $"format 3.0 uses {ConfVersion30FileCryptography.SaltBytes}.");
        }

        return new KeySlot(type, kdf, iterations, salt, wrappedKey) { Certificate = certificate };
    }

    /// <summary>
    /// A certificate slot's certificate, method and key exchange. The thumbprint and the subject
    /// must be what the certificate says, or the slot is refused: they are written for people and
    /// for the store lookup, and must not name another certificate than the one the slot binds.
    /// </summary>
    private static CertificateSlotData ParseCertificate(XmlElement element)
    {
        CertificateKeyMethod method = CertificateKeyMethods.Parse(element.GetAttribute("Method"));
        byte[] der = ReadBase64(element, "Certificate");
        byte[] keyExchange = ReadBase64(element, "KeyExchange");
        CertificateSlotData certificate = ReadCertificate(der, method, keyExchange);
        string thumbprint = element.GetAttribute("Thumbprint");
        if (!string.Equals(thumbprint, certificate.Thumbprint, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(element.GetAttribute("Subject"), certificate.Subject, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "The connections file has a certificate key slot whose Thumbprint or Subject is not " +
                "its certificate's.");
        }

        return certificate;

        // A value, not an assignment inside the try: mutation testing removes statements, and a
        // removed assignment would leave the local unassigned and the method unmeasured (#419).
        static CertificateSlotData ReadCertificate(byte[] der, CertificateKeyMethod method, byte[] keyExchange)
        {
            try
            {
                return new CertificateSlotData(der, method, keyExchange);
            }
            catch (CryptographicException ex)
            {
                throw new InvalidDataException(
                    "The connections file has a certificate key slot whose certificate cannot be read.", ex);
            }
        }
    }

    private static byte[] ReadBase64(XmlElement element, string attributeName)
    {
        if (!element.HasAttribute(attributeName))
        {
            throw new InvalidDataException($"The connections file has a key slot without {attributeName}.");
        }

        try
        {
            return Convert.FromBase64String(element.GetAttribute(attributeName));
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException(
                $"The connections file has a key slot whose {attributeName} is not base64.", ex);
        }
    }
}
