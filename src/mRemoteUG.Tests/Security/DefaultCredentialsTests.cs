using mRemoteUG.Security;
using mRemoteUG.Security.SymmetricEncryption;

using NUnit.Framework;


namespace mRemoteUG.Tests.Security;

/// <summary>
/// The fallback password, held in Settings protected with DPAPI; an old value under "mR3m" is still read.
/// </summary>
/// <remarks>
/// Each test writes <c>Settings.Default.DefaultPassword</c>, so the stored value is put back
/// afterwards: other fixtures and <c>--selftest</c> share the same settings instance.
/// </remarks>
[TestFixture]
public class DefaultCredentialsTests
{
    private string _originalStored = "";

    [SetUp]
    public void Setup()
    {
        _originalStored = Settings.Default.DefaultPassword;
    }

    [TearDown]
    public void TearDown()
    {
        Settings.Default.DefaultPassword = _originalStored;
    }

    [Test]
    public void NothingStoredReadsAsEmpty()
    {
        Settings.Default.DefaultPassword = "";

        Assert.That(DefaultCredentials.Password, Is.EqualTo(""));
    }

    [Test]
    public void APasswordSetIsReadBack()
    {
        DefaultCredentials.Password = "secret";

        Assert.Multiple(() =>
        {
            Assert.That(Settings.Default.DefaultPassword, Is.Not.EqualTo("secret"),
                        "The setting holds the cipher text, not the password.");
            Assert.That(DefaultCredentials.Password, Is.EqualTo("secret"));
        });
    }

    [Test]
    public void StoredTextThatIsNotBase64ReadsAsEmpty()
    {
        Settings.Default.DefaultPassword = "not base64 at all!";

        Assert.That(DefaultCredentials.Password, Is.EqualTo(""));
    }

    [Test]
    public void StoredTextEncryptedUnderAnotherKeyReadsAsEmpty()
    {
        Settings.Default.DefaultPassword =
            new AeadCryptographyProvider().Encrypt("secret", "another key");

        Assert.That(DefaultCredentials.Password, Is.EqualTo(""));
    }

    // The tests below work on a fresh settings instance that is never saved, so nothing
    // reaches the real user.config (#315).

    private const string LegacyKey = "mR3m";

    [Test]
    public void APasswordRoundTripsThroughWindowsDataProtection()
    {
        var settings = new Settings();

        DefaultCredentials.Write(settings, "secret");

        Assert.Multiple(() =>
        {
            Assert.That(settings.DefaultPassword, Does.StartWith(DefaultCredentials.ProtectedPrefix));
            Assert.That(settings.DefaultPassword, Does.Not.Contain("secret"));
            Assert.That(DefaultCredentials.Read(settings), Is.EqualTo("secret"));
        });
    }

    [Test]
    public void AnEmptyPasswordIsStoredEmpty()
    {
        var settings = new Settings { DefaultPassword = "something" };

        DefaultCredentials.Write(settings, "");

        Assert.That(settings.DefaultPassword, Is.Empty);
        Assert.That(DefaultCredentials.Read(settings), Is.Empty);
    }

    [Test]
    public void TheStoredValueNoLongerDecryptsWithThePublicKey()
    {
        var settings = new Settings();
        DefaultCredentials.Write(settings, "secret");
        string stored = settings.DefaultPassword;
        string withoutPrefix = stored[DefaultCredentials.ProtectedPrefix.Length..];

        Assert.Multiple(() =>
        {
            Assert.That(() => new AeadCryptographyProvider().Decrypt(stored, LegacyKey), Throws.Exception);
            Assert.That(() => new AeadCryptographyProvider().Decrypt(withoutPrefix, LegacyKey), Throws.Exception);
        });
    }

    [Test]
    public void AnOldValueIsStillRead()
    {
        var settings = new Settings
        {
            DefaultPassword = new AeadCryptographyProvider().Encrypt("secret", LegacyKey),
        };

        Assert.That(DefaultCredentials.Read(settings), Is.EqualTo("secret"));
    }

    [Test]
    public void AnOldValueIsConvertedOnce()
    {
        var settings = new Settings
        {
            DefaultPassword = new AeadCryptographyProvider().Encrypt("secret", LegacyKey),
        };

        DefaultCredentials.Conversion first = DefaultCredentials.ConvertLegacy(settings);
        string afterFirst = settings.DefaultPassword;
        DefaultCredentials.Conversion second = DefaultCredentials.ConvertLegacy(settings);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(DefaultCredentials.Conversion.Converted));
            Assert.That(afterFirst, Does.StartWith(DefaultCredentials.ProtectedPrefix));
            Assert.That(DefaultCredentials.Read(settings), Is.EqualTo("secret"));
            Assert.That(second, Is.EqualTo(DefaultCredentials.Conversion.None));
            Assert.That(settings.DefaultPassword, Is.EqualTo(afterFirst), "The second call leaves it alone.");
        });
    }

    [TestCase("not base64 at all!")]
    [TestCase("c2hvcnQ=")]
    public void AnUnreadableOldValueIsCleared(string stored)
    {
        var settings = new Settings { DefaultPassword = stored };

        DefaultCredentials.Conversion result = DefaultCredentials.ConvertLegacy(settings);

        Assert.That(result, Is.EqualTo(DefaultCredentials.Conversion.Cleared));
        Assert.That(settings.DefaultPassword, Is.Empty);
    }

    [Test]
    public void AnOldValueUnderAnotherKeyIsCleared()
    {
        var settings = new Settings
        {
            DefaultPassword = new AeadCryptographyProvider().Encrypt("secret", "another key"),
        };

        Assert.That(DefaultCredentials.ConvertLegacy(settings), Is.EqualTo(DefaultCredentials.Conversion.Cleared));
        Assert.That(settings.DefaultPassword, Is.Empty);
    }

    [Test]
    public void NothingStoredNeedsNoConversion()
    {
        var settings = new Settings { DefaultPassword = "" };

        Assert.That(DefaultCredentials.ConvertLegacy(settings), Is.EqualTo(DefaultCredentials.Conversion.None));
        Assert.That(settings.DefaultPassword, Is.Empty);
    }

    [Test]
    public void AProtectedValueThatDoesNotUnprotectReadsAsEmptyAndIsLeftAlone()
    {
        // For example a user.config copied from another account or machine.
        string stored = DefaultCredentials.ProtectedPrefix + "AAAAAAAAAAAAAAAAAAAAAA==";
        var settings = new Settings { DefaultPassword = stored };

        Assert.Multiple(() =>
        {
            Assert.That(DefaultCredentials.Read(settings), Is.Empty);
            Assert.That(DefaultCredentials.ConvertLegacy(settings), Is.EqualTo(DefaultCredentials.Conversion.None));
            Assert.That(settings.DefaultPassword, Is.EqualTo(stored));
        });
    }
}
