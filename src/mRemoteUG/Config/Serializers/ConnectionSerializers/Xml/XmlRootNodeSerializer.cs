using System.Xml.Linq;

using mRemoteUG.Security;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.Config.Serializers.Xml;

public class XmlRootNodeSerializer
{
    /// <param name="rootNodeInfo">The root: its name, and whether the file has a password of its own.</param>
    /// <param name="fileCryptography">The file's cryptography: the profile the root declares, and
    /// the key the Protected marker is encrypted under.</param>
    public static XElement SerializeRootNodeInfo(
        RootNodeInfo rootNodeInfo,
        IConnectionsFileCryptography fileCryptography)
    {
        EncryptionProfile profile = fileCryptography.Profile;
        bool fullFileEncryption = profile.Scope == EncryptionScope.FullFile;
        // 3.0 keeps the cipher names, so an older build parses the root and refuses the file by
        // its version. The KDF count and the Protected marker belong to 2.9: in 3.0 the key slot
        // carries the one and its type replaces the other (ADR-0051). The slot itself is an
        // element, added by the compiler once the document is complete.
        bool confVersion29 = profile.FormatVersion == EncryptionProfile.ConfVersion29;
        XNamespace xmlNamespace = "http://mremoteng.org";
        var element = new XElement(xmlNamespace + "Connections");
        element.Add(new XAttribute(XNamespace.Xmlns + "mrng", xmlNamespace));
        element.Add(new XAttribute(XName.Get("Name"), rootNodeInfo.Name));
        element.Add(new XAttribute(XName.Get("Export"), "false"));
        element.Add(new XAttribute(XName.Get("EncryptionEngine"), profile.CipherEngine));
        element.Add(new XAttribute(XName.Get("BlockCipherMode"), profile.CipherMode));
        if (confVersion29)
        {
            element.Add(new XAttribute(XName.Get("KdfIterations"), profile.KeyDerivationIterations));
        }

        element.Add(new XAttribute(XName.Get("FullFileEncryption"), fullFileEncryption.ToString().ToLowerInvariant()));
        if (confVersion29)
        {
            element.Add(CreateProtectedAttribute(rootNodeInfo, fileCryptography));
        }

        // 2.9 marks the AES-GCM envelope with a 96-bit nonce. Files at 2.8 and below were
        // written with a 128-bit nonce that AesGcm cannot read, so the deserializer refuses
        // them outright rather than failing later as a wrong password.
        element.Add(new XAttribute(XName.Get("ConfVersion"), profile.FormatVersion));
        return element;
    }

    private static XAttribute CreateProtectedAttribute(RootNodeInfo rootNodeInfo,
                                                       IConnectionsFileCryptography fileCryptography)
    {
        var attribute = new XAttribute(XName.Get("Protected"), "");
        string plainText = rootNodeInfo.Password ? "ThisIsProtected" : "ThisIsNotProtected";
        attribute.Value = fileCryptography.EncryptValue("Protected", plainText);
        return attribute;
    }
}
