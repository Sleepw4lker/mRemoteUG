using System.Globalization;
using System.Text;

namespace mRemoteUG.Security;

/// <summary>
/// The canonical form of a 3.0 file's header, which the header MAC covers (ADR-0053): every
/// attribute of the root and the complete key slot list with each slot's parameters.
/// </summary>
/// <remarks>
/// <para>
/// The form is a sequence of fields, each written as its UTF-8 byte length in decimal ASCII, a
/// colon, and its UTF-8 bytes, with nothing between fields. The length prefix makes it
/// unambiguous whatever a value contains, so no character needs escaping. The fields are:
/// </para>
/// <list type="number">
/// <item><c>mRemoteUG/3.0|header-mac</c></item>
/// <item><c>root</c>, the number of root attributes, then each attribute's name and value,
/// sorted by name (ordinal, UTF-16 code units).</item>
/// <item><c>slots</c>, the number of slots, then for each slot in document order the number of
/// its attributes and each attribute's name and value, sorted by name in the same way.</item>
/// </list>
/// <para>
/// Which attributes those are is the XML layer's business (<c>ConfVersion30HeaderXml</c>):
/// everything but the MAC itself and namespace declarations.
/// </para>
/// </remarks>
public static class ConfVersion30Header
{
    /// <summary>The root attribute that carries the MAC, in base64.</summary>
    public const string MacAttributeName = "HeaderMac";

    internal const string Label = ConfVersion30FileCryptography.Domain + "|header-mac";

    /// <param name="rootAttributes">The root's attributes, in any order.</param>
    /// <param name="slots">Each slot's attributes, in any order; the slots in document order.</param>
    public static byte[] Canonicalize(
        IReadOnlyList<(string Name, string Value)> rootAttributes,
        IReadOnlyList<IReadOnlyList<(string Name, string Value)>> slots)
    {
        ArgumentNullException.ThrowIfNull(rootAttributes);

        ArgumentNullException.ThrowIfNull(slots);

        var form = new MemoryStream();
        WriteField(form, Label);
        WriteField(form, "root");
        WriteAttributes(form, rootAttributes);
        WriteField(form, "slots");
        WriteField(form, slots.Count.ToString(CultureInfo.InvariantCulture));
        foreach (IReadOnlyList<(string Name, string Value)> slot in slots)
        {
            WriteAttributes(form, slot);
        }

        return form.ToArray();
    }

    private static void WriteAttributes(MemoryStream form, IReadOnlyList<(string Name, string Value)> attributes)
    {
        WriteField(form, attributes.Count.ToString(CultureInfo.InvariantCulture));
        foreach ((string name, string value) in attributes.OrderBy(attribute => attribute.Name, StringComparer.Ordinal))
        {
            WriteField(form, name);
            WriteField(form, value);
        }
    }

    private static void WriteField(MemoryStream form, string field)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(field);
        form.Write(Encoding.ASCII.GetBytes(bytes.Length.ToString(CultureInfo.InvariantCulture) + ":"));
        form.Write(bytes);
    }
}
