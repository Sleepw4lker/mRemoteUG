using System.Text;

using mRemoteUG.Connection.Protocol.RDP;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// What <see cref="AzureLoadBalanceInfoEncoder.Encode"/> hands the RDP ActiveX control when
/// "Use UTF-8 for LoadBalanceInfo" is on.
/// </summary>
/// <remarks>
/// The control passes the UTF-16 string's bytes on unchanged, so the bytes behind the result must be
/// exactly the UTF-8 text, a space if the count would otherwise be odd, and <c>\r\n</c> last.
/// </remarks>
[TestFixture]
public class AzureLoadBalanceInfoEncoderTests
{
    private static readonly byte[] s_spaceCrLf = [0x20, 0x0D, 0x0A];
    private static readonly byte[] s_crLf = [0x0D, 0x0A];

    // U+00FC takes 2 UTF-8 bytes, U+20AC 3 and the emoji 4: a character count that differs in parity from the
    // byte count is what used to drop the final \n.
    [TestCase("ab", false, TestName = "ASCII, even length")]
    [TestCase("abc", true, TestName = "ASCII, odd length")]
    [TestCase("\u00FC", false, TestName = "One 2-byte character")]
    [TestCase("x\u00FC", true, TestName = "ASCII and a 2-byte character")]
    [TestCase("\u20AC", true, TestName = "One 3-byte character")]
    [TestCase("\U0001F600", false, TestName = "One 4-byte character")]
    [TestCase("tsv://\u00FC\u20AC\U0001F600", true, TestName = "Mixed widths")]
    public void Encode_BytesAreTheUtf8TextThenPaddingThenCrLf(string loadBalanceInfo, bool padded)
    {
        byte[] expected = [.. Encoding.UTF8.GetBytes(loadBalanceInfo), .. padded ? s_spaceCrLf : s_crLf];

        string encoded = AzureLoadBalanceInfoEncoder.Encode(loadBalanceInfo);

        Assert.That(Encoding.Unicode.GetBytes(encoded), Is.EqualTo(expected));
    }

    // The strings the encoder returned before the padding counted bytes: ASCII tokens, the only ones
    // a broker is known to issue, must not change by a single byte.
    [TestCase("ab", "\u6261\u0A0D")]
    [TestCase("abc", "\u6261\u2063\u0A0D")]
    [TestCase("Cookie: mstshash=vm1", "\u6F43\u6B6F\u6569\u203A\u736D\u7374\u6168\u6873\u763D\u316D\u0A0D")]
    public void Encode_AsciiOutputIsUnchanged(string loadBalanceInfo, string previousOutput)
    {
        Assert.That(AzureLoadBalanceInfoEncoder.Encode(loadBalanceInfo), Is.EqualTo(previousOutput));
    }
}
