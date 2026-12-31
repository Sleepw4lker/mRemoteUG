using mRemoteUG.Config.Settings;

using NUnit.Framework;


namespace mRemoteUG.Tests.Config;

/// <summary>
/// Each test works on a fresh settings instance that is never saved, so nothing reaches the real
/// user.config.
/// </summary>
public class StoredDefaultPasswordsTests
{
    [Test]
    public void ClearsBothStoredPasswordsAndSaysSo()
    {
        var settings = new mRemoteUG.Settings
        {
            ConDefaultPassword = "left-over",
            ConDefaultRDGatewayPassword = "left-over",
        };

        bool cleared = StoredDefaultPasswords.Clear(settings);

        Assert.That(cleared, Is.True);
        Assert.That(settings.ConDefaultPassword, Is.Empty);
        Assert.That(settings.ConDefaultRDGatewayPassword, Is.Empty);
    }

    [TestCase("left-over", "")]
    [TestCase("", "left-over")]
    public void ClearsEitherOneOnItsOwn(string password, string gatewayPassword)
    {
        var settings = new mRemoteUG.Settings
        {
            ConDefaultPassword = password,
            ConDefaultRDGatewayPassword = gatewayPassword,
        };

        Assert.That(StoredDefaultPasswords.Clear(settings), Is.True);
        Assert.That(settings.ConDefaultPassword, Is.Empty);
        Assert.That(settings.ConDefaultRDGatewayPassword, Is.Empty);
    }

    [Test]
    public void ReportsNothingClearedWhenNothingWasStored()
    {
        var settings = new mRemoteUG.Settings
        {
            ConDefaultPassword = string.Empty,
            ConDefaultRDGatewayPassword = string.Empty,
        };

        Assert.That(StoredDefaultPasswords.Clear(settings), Is.False);
    }
}
