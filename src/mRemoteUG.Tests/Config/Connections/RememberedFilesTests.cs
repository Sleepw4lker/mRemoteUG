using mRemoteUG.Config.Connections;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Connections;

public class RememberedFilesTests
{
    [Test]
    public void AFileIsFoundUnderAnySpellingAndAddedOnce()
    {
        string setting = RememberedFiles.Add("", @"C:\data\confCons.xml");

        Assert.Multiple(() =>
        {
            Assert.That(RememberedFiles.Contains(setting, @"c:\DATA\x\..\confcons.XML"), Is.True);
            Assert.That(RememberedFiles.Contains(setting, @"C:\data\other.xml"), Is.False);
            Assert.That(RememberedFiles.Add(setting, @"c:\DATA\confcons.xml"), Is.EqualTo(setting));
        });
    }

    [Test]
    public void BeyondTheMostTheFileAddedFirstIsDropped()
    {
        string setting = "";
        foreach (string name in new[] { "a", "b", "c" })
        {
            setting = RememberedFiles.Add(setting, $@"C:\{name}.xml", most: 2);
        }

        Assert.That(setting, Is.EqualTo(@"C:\b.xml|C:\c.xml"));
    }

    [Test]
    public void ARemovedFileIsForgottenAndTheOthersStay()
    {
        Assert.That(RememberedFiles.Remove(@"C:\a.xml|C:\b.xml", @"c:\A.xml"), Is.EqualTo(@"C:\b.xml"));
    }
}
