using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace mRemoteUG.Tests.TestHelpers;

/// <summary>
/// Writes a file that identifies itself the way a Chocolatey ShimGen launcher does, so a test can
/// point PuTTY's path at one without Chocolatey on the machine.
/// <see cref="WritePutty(string, string, int, int)"/> writes one that identifies itself as a PuTTY
/// of a given version instead, for the minimum-version check and the build detection.
/// </summary>
/// <remarks>
/// A shim is told apart only by its version resource (FileDescription "ShimGen generated shim -
/// Chocolatey Shim"), so the stub is a copy of an existing PE - this test assembly - with every
/// native resource replaced by a version resource carrying that description. It is never run.
/// </remarks>
internal static class LauncherShimStub
{
    /// <summary>The FileDescription of a real ShimGen shim, as read off one with FileVersionInfo.</summary>
    public const string ChocolateyShimDescription = "ShimGen generated shim - Chocolatey Shim";

    private const ushort EnglishUnitedStates = 0x0409;
    private const ushort UnicodeCodePage = 0x04B0;
    private static readonly IntPtr s_rtVersion = 16;
    private static readonly IntPtr s_versionResourceId = 1;

    /// <summary>Writes the stub at <paramref name="path"/> with the given FileDescription.</summary>
    public static void Write(string path, string fileDescription)
    {
        Write(path, fileDescription, null, 1, 0, null);
    }

    /// <summary>
    /// Writes a stub that <c>PuttyTypeDetector</c> takes for PuTTY (InternalName "PuTTY") or
    /// PuTTYNG ("PuTTYNG"), with the numeric file version <paramref name="major"/>.<paramref name="minor"/>.
    /// </summary>
    public static void WritePutty(string path, string internalName, int major, int minor)
    {
        WritePutty(path, internalName, major, minor, null);
    }

    /// <summary>As above, with a ProductVersion string, which is where Xming's PuTTY names itself.</summary>
    public static void WritePutty(string path, string internalName, int major, int minor, string? productVersion)
    {
        Write(path, "SSH, Telnet, Rlogin, and SUPDUP client", internalName, major, minor, productVersion);
    }

    private static void Write(string path, string fileDescription, string? internalName, int major, int minor,
                              string? productVersion)
    {
        File.Copy(typeof(LauncherShimStub).Assembly.Location, path, true);
        byte[] resource = BuildVersionResource(fileDescription, internalName, major, minor, productVersion);

        IntPtr update = BeginUpdateResource(path, true);
        if (update == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"BeginUpdateResource({path})");
        }

        if (!UpdateResource(update, s_rtVersion, s_versionResourceId, EnglishUnitedStates, resource,
                            (uint)resource.Length))
        {
            int error = Marshal.GetLastPInvokeError();
            EndUpdateResource(update, true);
            throw new Win32Exception(error, $"UpdateResource({path})");
        }

        if (!EndUpdateResource(update, false))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"EndUpdateResource({path})");
        }
    }

    /// <summary>A VS_VERSIONINFO with one string table (en-US, Unicode) holding FileDescription.</summary>
    private static byte[] BuildVersionResource(string fileDescription, string? internalName, int major, int minor,
                                                string? productVersion)
    {
        byte[] fixedFileInfo = new byte[52];
        BitConverter.GetBytes(0xFEEF04BDu).CopyTo(fixedFileInfo, 0); // dwSignature
        BitConverter.GetBytes(0x00010000u).CopyTo(fixedFileInfo, 4); // dwStrucVersion
        BitConverter.GetBytes((uint)((major << 16) | minor)).CopyTo(fixedFileInfo, 8); // dwFileVersionMS
        BitConverter.GetBytes(0x00000004u).CopyTo(fixedFileInfo, 32); // dwFileOS: VOS__WINDOWS32
        BitConverter.GetBytes(0x00000001u).CopyTo(fixedFileInfo, 36); // dwFileType: VFT_APP

        // FileVersionInfo takes a string table only if it has a FileVersion; without one it moves
        // on to its fallback code pages and reads every string back empty.
        byte[] description = Text("FileDescription", fileDescription);
        byte[] fileVersion = Text("FileVersion", $"{major}.{minor}.0.0");
        var strings = new List<byte[]> { description, fileVersion };
        if (internalName is not null)
        {
            strings.Add(Text("InternalName", internalName));
        }

        if (productVersion is not null)
        {
            strings.Add(Text("ProductVersion", productVersion));
        }

        byte[] stringTable = Block("040904B0", [], 0, true, [.. strings]);
        byte[] stringFileInfo = Block("StringFileInfo", [], 0, true, stringTable);

        byte[] translation = new byte[4];
        BitConverter.GetBytes(EnglishUnitedStates).CopyTo(translation, 0);
        BitConverter.GetBytes(UnicodeCodePage).CopyTo(translation, 2);
        byte[] var = Block("Translation", translation, 4, false);
        byte[] varFileInfo = Block("VarFileInfo", [], 0, true, var);

        return Block("VS_VERSION_INFO", fixedFileInfo, 52, false, stringFileInfo, varFileInfo);
    }

    /// <summary>
    /// One version-resource block: wLength, wValueLength, wType, the key, padding, the value, then
    /// each child on a 32-bit boundary. wLength counts everything but trailing padding.
    /// </summary>
    private static byte[] Block(string key, byte[] value, ushort valueLength, bool isText, params byte[][] children)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); // wLength, patched below
        writer.Write(valueLength);
        writer.Write((ushort)(isText ? 1 : 0));
        writer.Write(Utf16Z(key));
        PadToDword(writer);
        writer.Write(value);
        foreach (byte[] child in children)
        {
            PadToDword(writer);
            writer.Write(child);
        }

        writer.Flush();
        byte[] block = stream.ToArray();
        BitConverter.GetBytes((ushort)block.Length).CopyTo(block, 0);
        return block;
    }

    /// <summary>A String block; its wValueLength counts characters, terminator included.</summary>
    private static byte[] Text(string key, string value) =>
        Block(key, Utf16Z(value), (ushort)(value.Length + 1), true);

    private static void PadToDword(BinaryWriter writer)
    {
        while (writer.BaseStream.Position % 4 != 0)
        {
            writer.Write((byte)0);
        }
    }

    private static byte[] Utf16Z(string text) => Encoding.Unicode.GetBytes(text + "\0");

    [DllImport("kernel32.dll", EntryPoint = "BeginUpdateResourceW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr BeginUpdateResource(
        string fileName, [MarshalAs(UnmanagedType.Bool)] bool deleteExistingResources);

    [DllImport("kernel32.dll", EntryPoint = "UpdateResourceW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language,
                                              byte[] data, uint size);

    [DllImport("kernel32.dll", EntryPoint = "EndUpdateResourceW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndUpdateResource(IntPtr update, [MarshalAs(UnmanagedType.Bool)] bool discard);
}
