using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

/// <summary>
/// How the property grid shows a connection's on/off settings, and reads back what the user picks
/// or types.
/// </summary>
public class YesNoTypeConverterTests
{
    private static readonly bool[] s_yesAndNo = [true, false];

    private readonly MiscTools.YesNoTypeConverter _converter = new();

    [Test]
    public void TrueAndFalseAreShownAsYesAndNo()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_converter.ConvertTo(null, null, true, typeof(string)), Is.EqualTo(Language.strYes));
            Assert.That(_converter.ConvertTo(null, null, false, typeof(string)), Is.EqualTo(Language.strNo));
        });
    }

    /// <summary>
    /// What the grid shows reads back as itself, and so does the same word typed in another case.
    /// </summary>
    [Test]
    public void YesAndNoAreReadBackInAnyCase()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_converter.ConvertFrom(null, null, Language.strYes), Is.EqualTo(true));
            Assert.That(_converter.ConvertFrom(null, null, Language.strNo), Is.EqualTo(false));
            Assert.That(_converter.ConvertFrom(null, null, Language.strYes.ToUpperInvariant()), Is.EqualTo(true));
            Assert.That(_converter.ConvertFrom(null, null, Language.strNo.ToLowerInvariant()), Is.EqualTo(false));
        });
    }

    /// <summary>
    /// Anything else typed into the grid is refused, so the grid keeps the old value and says so,
    /// rather than storing a guess.
    /// </summary>
    [TestCase("maybe")]
    [TestCase("")]
    public void AnyOtherTextIsRefused(string typed)
    {
        Assert.Throws<FormatException>(() => _converter.ConvertFrom(null, null, typed));
    }

    /// <summary>The grid's drop-down offers exactly the two values.</summary>
    [Test]
    public void TheDropDownOffersYesAndNo()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_converter.GetStandardValuesSupported(null), Is.True);
            Assert.That(_converter.GetStandardValues(null), Is.EquivalentTo(s_yesAndNo));
        });
    }
}
