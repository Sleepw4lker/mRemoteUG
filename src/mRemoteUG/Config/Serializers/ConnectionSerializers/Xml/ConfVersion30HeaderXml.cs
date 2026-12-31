using System.Xml;
using System.Xml.Linq;

using mRemoteUG.Security;

namespace mRemoteUG.Config.Serializers.Xml;

/// <summary>
/// The header MAC of a 3.0 file in XML (ADR-0053): which attributes it covers, writing it on the
/// root, and checking it.
/// </summary>
/// <remarks>
/// It covers every attribute of the root except the MAC itself and namespace declarations, and
/// every attribute of every <c>KeySlot</c> child of the root, in document order. A namespace
/// declaration is not an attribute of the document (the XML Infoset keeps them apart) and is not
/// covered. An attribute outside the empty namespace is named <c>{namespace}local-name</c>; this
/// build writes none, so one in a file changes the MAC.
/// </remarks>
internal static class ConfVersion30HeaderXml
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>Adds the MAC to <paramref name="root"/>, whose key slots must already be in place.</summary>
    public static void Sign(XElement root, ConfVersion30FileCryptography fileCryptography)
    {
        ArgumentNullException.ThrowIfNull(root);

        ArgumentNullException.ThrowIfNull(fileCryptography);

        var rootAttributes = Covered(root.Attributes()).ToList();
        var slots = root.Elements(XName.Get(KeySlotXml.ElementName, ""))
            .Select(slot => (IReadOnlyList<(string Name, string Value)>)Covered(slot.Attributes()).ToList())
            .ToList();
        root.Add(new XAttribute(
            ConfVersion30Header.MacAttributeName, fileCryptography.ComputeHeaderMac(rootAttributes, slots)));
    }

    /// <summary>The MAC the root as it stands should carry.</summary>
    public static string ComputeMac(XmlElement root, ConfVersion30FileCryptography fileCryptography)
    {
        ArgumentNullException.ThrowIfNull(fileCryptography);

        (List<(string Name, string Value)> rootAttributes, List<IReadOnlyList<(string Name, string Value)>> slots) =
            Header(root);
        return fileCryptography.ComputeHeaderMac(rootAttributes, slots);
    }

    /// <summary>Whether the root carries its MAC, unchanged.</summary>
    public static bool IsAuthentic(XmlElement root, ConfVersion30FileCryptography fileCryptography)
    {
        ArgumentNullException.ThrowIfNull(fileCryptography);

        if (!root.HasAttribute(ConfVersion30Header.MacAttributeName))
        {
            return false;
        }

        (List<(string Name, string Value)> rootAttributes, List<IReadOnlyList<(string Name, string Value)>> slots) =
            Header(root);
        return fileCryptography.HeaderMacMatches(
            root.GetAttribute(ConfVersion30Header.MacAttributeName), rootAttributes, slots);
    }

    private static (List<(string Name, string Value)> Root, List<IReadOnlyList<(string Name, string Value)>> Slots)
        Header(XmlElement root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var rootAttributes = Covered(root.Attributes.OfType<XmlAttribute>()).ToList();
        var slots = root.ChildNodes.OfType<XmlElement>()
            .Where(element => element.Name == KeySlotXml.ElementName)
            .Select(slot => (IReadOnlyList<(string Name, string Value)>)Covered(
                slot.Attributes.OfType<XmlAttribute>()).ToList())
            .ToList();
        return (rootAttributes, slots);
    }

    private static IEnumerable<(string Name, string Value)> Covered(IEnumerable<XAttribute> attributes)
    {
        return attributes
            .Where(attribute => !attribute.IsNamespaceDeclaration)
            .Select(attribute => (Name(attribute.Name.NamespaceName, attribute.Name.LocalName), attribute.Value))
            .Where(attribute => attribute.Item1 != ConfVersion30Header.MacAttributeName);
    }

    private static IEnumerable<(string Name, string Value)> Covered(IEnumerable<XmlAttribute> attributes)
    {
        return attributes
            .Where(attribute => attribute.NamespaceURI != XmlnsNamespace)
            .Select(attribute => (Name(attribute.NamespaceURI, attribute.LocalName), attribute.Value))
            .Where(attribute => attribute.Item1 != ConfVersion30Header.MacAttributeName);
    }

    private static string Name(string namespaceName, string localName)
    {
        return namespaceName.Length == 0 ? localName : $"{{{namespaceName}}}{localName}";
    }
}
