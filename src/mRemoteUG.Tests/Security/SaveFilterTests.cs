using mRemoteUG.Security;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

public class SaveFilterTests
{
    /// <summary>
    /// An export to CSV writes passwords in plain text, so an export leaves them out unless the
    /// user asks for them.
    /// </summary>
    [Test]
    public void AnExportFilterLeavesPasswordsOut()
    {
        var filter = SaveFilter.ForExport();

        Assert.That(filter.SavePassword, Is.False);
    }

    [Test]
    public void AnExportFilterKeepsTheOtherPropertiesIn()
    {
        var filter = SaveFilter.ForExport();

        Assert.Multiple(() =>
        {
            Assert.That(filter.SaveUsername, Is.True);
            Assert.That(filter.SaveDomain, Is.True);
            Assert.That(filter.SaveInheritance, Is.True);
        });
    }

    /// <summary>
    /// The connections file encrypts its passwords and is where they live, so its save keeps
    /// writing them.
    /// </summary>
    [Test]
    public void TheConnectionsFileFilterKeepsPasswords()
    {
        Assert.That(new SaveFilter().SavePassword, Is.True);
    }
}
