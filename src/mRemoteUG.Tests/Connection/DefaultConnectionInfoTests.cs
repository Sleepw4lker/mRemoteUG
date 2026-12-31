using System.Configuration;
using System.Reflection;

using mRemoteUG.Connection;
using mRemoteUG.Tests.TestHelpers;

using NUnit.Framework;


namespace mRemoteUG.Tests.Connection;

public class DefaultConnectionInfoTests
{
    // Rebuilt by [SetUp] before each test, so null! rather than an initializer here;
    // see ADR-0022 on when that is the right answer.
    private ConnectionInfo _randomizedConnectionInfo = null!;

    [SetUp]
    public void Setup()
    {
        _randomizedConnectionInfo = ConnectionInfoHelpers.GetRandomizedConnectionInfo();
    }

    [TestCaseSource(nameof(GetConnectionInfoProperties))]
    public void LoadingDefaultInfoUpdatesAllProperties(PropertyInfo property)
    {
        DefaultConnectionInfo.Instance.LoadFrom(_randomizedConnectionInfo);
        object? valueInDestination = property.GetValue(DefaultConnectionInfo.Instance);
        object? valueInSource = property.GetValue(_randomizedConnectionInfo);
        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
    }

    [TestCaseSource(nameof(GetConnectionInfoProperties))]
    public void SavingDefaultConnectionInfoExportsAllProperties(PropertyInfo property)
    {
        var saveTarget = new ConnectionInfo();
        object? randomizedValue = property.GetValue(_randomizedConnectionInfo);
        property.SetValue(DefaultConnectionInfo.Instance, randomizedValue);
        DefaultConnectionInfo.Instance.SaveTo(saveTarget);
        object? valueInDestination = property.GetValue(saveTarget);
        object? valueInSource = property.GetValue(DefaultConnectionInfo.Instance);
        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
    }

    [TestCaseSource(nameof(GetConnectionInfoProperties))]
    public void CanSaveDefaultConnectionToModelWithAllStringProperties(PropertyInfo property)
    {
        var saveTarget = new SerializableConnectionInfoAllPropertiesOfType<string>();

        // randomize default connnection values to ensure we dont get false passing tests
        object? randomizedValue = property.GetValue(_randomizedConnectionInfo);
        property.SetValue(DefaultConnectionInfo.Instance, randomizedValue);

        DefaultConnectionInfo.Instance.SaveTo(saveTarget);

        string? valueInSource = property.GetValue(DefaultConnectionInfo.Instance)?.ToString();
        PropertyInfo targetProperty = saveTarget.GetType().GetProperty(property.Name)
                                      ?? throw new AssertionException($"the model has no {property.Name}");
        string? valueInDestination = targetProperty.GetValue(saveTarget)?.ToString();
        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
    }

    // Startup and the options dialog load and save the default connection through
    // Settings.Default with a "ConDefault" prefix, by reflection. A property with no matching
    // setting is skipped with only a logged error, so its default is never loaded or saved.
    [TestCaseSource(nameof(GetConnectionInfoProperties))]
    public void EveryConnectionPropertyHasAUserSetting(PropertyInfo property)
    {
        string settingName = "ConDefault" + property.Name;

        PropertyInfo? setting = typeof(Settings).GetProperty(settingName);

        Assert.That(setting, Is.Not.Null, $"Settings has no {settingName}");
        Assert.That(setting!.GetCustomAttribute<UserScopedSettingAttribute>(), Is.Not.Null,
            $"{settingName} is not user-scoped, so it cannot be saved");
    }

    // The settings are written to user.config as plain text by LocalFileSettingsProvider, so a
    // password must never reach them (#316). Before the fix this test measured the opposite: the
    // setting's serialized value, the text the provider writes, was the password itself. A fresh
    // Settings instance is a scratch copy that is never saved, so the real user.config is untouched.
    [TestCase(nameof(ConnectionInfo.Password))]
    [TestCase(nameof(ConnectionInfo.RDGatewayPassword))]
    public void SavingTheDefaultsDoesNotPutAPasswordInUserConfig(string propertyName)
    {
        const string secret = "issue-316-secret";
        var settings = new Settings();
        PropertyInfo property = typeof(ConnectionInfo).GetProperty(propertyName)!;
        object? original = property.GetValue(DefaultConnectionInfo.Instance);
        try
        {
            property.SetValue(DefaultConnectionInfo.Instance, secret);
            DefaultConnectionInfo.Instance.SaveTo(settings, a => "ConDefault" + a);

            SettingsPropertyValue stored = settings.PropertyValues["ConDefault" + propertyName];
            Assert.That(stored?.SerializedValue, Is.Not.EqualTo(secret));
        }
        finally
        {
            property.SetValue(DefaultConnectionInfo.Instance, original);
        }
    }

    [TestCase(nameof(ConnectionInfo.Password))]
    [TestCase(nameof(ConnectionInfo.RDGatewayPassword))]
    public void LoadingTheDefaultsDoesNotTakeAPasswordFromUserConfig(string propertyName)
    {
        var settings = new Settings();
        typeof(Settings).GetProperty("ConDefault" + propertyName)!.SetValue(settings, "left-over");
        PropertyInfo property = typeof(ConnectionInfo).GetProperty(propertyName)!;
        object? original = property.GetValue(DefaultConnectionInfo.Instance);
        try
        {
            property.SetValue(DefaultConnectionInfo.Instance, string.Empty);
            DefaultConnectionInfo.Instance.LoadFrom(settings, a => "ConDefault" + a);

            Assert.That(property.GetValue(DefaultConnectionInfo.Instance), Is.Empty);
        }
        finally
        {
            property.SetValue(DefaultConnectionInfo.Instance, original);
        }
    }

    [Test]
    public void ANewConnectionTakesNoPasswordFromTheDefaults()
    {
        var saveTarget = new ConnectionInfo();
        string originalPassword = DefaultConnectionInfo.Instance.Password;
        string originalGatewayPassword = DefaultConnectionInfo.Instance.RDGatewayPassword;
        try
        {
            DefaultConnectionInfo.Instance.Password = "issue-316-secret";
            DefaultConnectionInfo.Instance.RDGatewayPassword = "issue-316-secret";
            DefaultConnectionInfo.Instance.SaveTo(saveTarget);

            Assert.That(saveTarget.Password, Is.Empty);
            Assert.That(saveTarget.RDGatewayPassword, Is.Empty);
        }
        finally
        {
            DefaultConnectionInfo.Instance.Password = originalPassword;
            DefaultConnectionInfo.Instance.RDGatewayPassword = originalGatewayPassword;
        }
    }

    // In memory only: Settings.Default is never saved here, and the value is put back.
    [Test]
    public void ANewConnectionDoesNotReadTheGatewayPasswordSetting()
    {
        string stored = Settings.Default.ConDefaultRDGatewayPassword;
        try
        {
            Settings.Default.ConDefaultRDGatewayPassword = "left-over";

            Assert.That(new ConnectionInfo().RDGatewayPassword, Is.Empty);
        }
        finally
        {
            Settings.Default.ConDefaultRDGatewayPassword = stored;
        }
    }

    private static IEnumerable<PropertyInfo> GetConnectionInfoProperties()
    {
        return DefaultConnectionInfo.Instance.GetSerializableProperties();
    }
}
