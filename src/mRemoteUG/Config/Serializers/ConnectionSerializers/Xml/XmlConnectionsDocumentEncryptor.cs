using System.Xml;
using System.Xml.Linq;

using mRemoteUG.Security;

namespace mRemoteUG.Config.Serializers.Xml;

public class XmlConnectionsDocumentEncryptor
{
    private readonly IConnectionsFileCryptography _fileCryptography;

    public XmlConnectionsDocumentEncryptor(IConnectionsFileCryptography fileCryptography)
    {
        _fileCryptography = fileCryptography;
    }

    public XDocument EncryptDocument(XDocument documentToEncrypt)
    {
        // A document without a root used to fail with a NullReferenceException at the first
        // read of it below; it still fails there, now saying why.
        XElement root = documentToEncrypt.Root
            ?? throw new ArgumentException("The document has no root element.", nameof(documentToEncrypt));
        string contentToEncrypt = GetContentToEncrypt(root);
        string encryptedContent = _fileCryptography.EncryptDocument(contentToEncrypt);
        XDocument encryptedDocument =
            _fileCryptography.Profile.FormatVersion == EncryptionProfile.ConfVersion30
                ? ReplaceWithEncryptedContentElement(root, encryptedContent)
                : ReplaceInnerXml(root, encryptedContent);
        return encryptedDocument;
    }

    /// <summary>
    /// 3.0 puts the encrypted document in an element of its own rather than in the root's text,
    /// so that the key slot can sit beside it and the schema can say what the root holds.
    /// </summary>
    private static XDocument ReplaceWithEncryptedContentElement(XElement originalRoot, string newContent)
    {
        XElement newRootElement = ShallowCloneRootNode(originalRoot);
        newRootElement.Add(new XElement(XName.Get(ConfVersion30FileCryptography.DocumentName, ""), newContent));
        return new XDocument(newRootElement);
    }

    private static string GetContentToEncrypt(XNode element)
    {
        XmlReader reader = element.CreateReader();
        reader.MoveToContent();
        return reader.ReadInnerXml();
    }

    private static XDocument ReplaceInnerXml(XElement originalRoot, string newContent)
    {
        XElement newRootElement = ShallowCloneRootNode(originalRoot);
        newRootElement.SetValue(newContent);
        return new XDocument(newRootElement);
    }

    private static XElement ShallowCloneRootNode(XElement originalElement)
    {
        var newElement = new XElement(originalElement.Name);
        foreach (XAttribute attribute in originalElement.Attributes())
        {
            newElement.Add(new XAttribute(attribute));
        }

        return newElement;
    }
}
