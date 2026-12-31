using System.Configuration;
using System.Globalization;
using System.Reflection;

using mRemoteUG.App;


namespace mRemoteUG.Connection;

public class DefaultConnectionInfo : ConnectionInfo
{
    public static DefaultConnectionInfo Instance { get; } = new DefaultConnectionInfo();

    /// <summary>
    /// Never defaults. The defaults are kept in user.config, which LocalFileSettingsProvider writes
    /// as plain text, so a password saved here sat on disk unencrypted (#316). The same password
    /// for every connection is what Options, Credentials is for.
    /// </summary>
    private static readonly string[] s_passwordProperties =
    [
        nameof(Password),
        nameof(RDGatewayPassword),
    ];

    private DefaultConnectionInfo()
    {
        IsDefault = true;
        Inheritance = DefaultConnectionInheritance.Instance;
    }

    public override IEnumerable<PropertyInfo> GetSerializableProperties()
    {
        return base.GetSerializableProperties().Where(property => !s_passwordProperties.Contains(property.Name));
    }

    public void LoadFrom<TSource>(TSource sourceInstance, Func<string, string>? propertyNameMutator = null)
    {
        if (propertyNameMutator == null)
        {
            propertyNameMutator = a => a;
        }

        IEnumerable<PropertyInfo> connectionProperties = GetSerializableProperties();
        foreach (PropertyInfo property in connectionProperties)
        {
            try
            {
                string expectedPropertyName = propertyNameMutator(property.Name);
                PropertyInfo? propertyFromSource = typeof(TSource).GetProperty(expectedPropertyName);
                if (propertyFromSource == null)
                {
                    throw new SettingsPropertyNotFoundException(
                        $"No property with name '{expectedPropertyName}' found.");
                }

                object? valueFromSource = propertyFromSource.GetValue(sourceInstance, null);

                if (property.PropertyType.IsEnum)
                {
                    // A null source parses as "", which Enum.Parse rejects into the catch below, as the
                    // NullReferenceException it used to throw here did.
                    string enumText = valueFromSource?.ToString() ?? string.Empty;
                    property.SetValue(Instance, Enum.Parse(property.PropertyType, enumText), null);
                    continue;
                }

                property.SetValue(
                    Instance,
                    Convert.ChangeType(valueFromSource, property.PropertyType, CultureInfo.InvariantCulture),
                    null);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(
                    $"Error loading default connectioninfo property {property.Name}",
                    ex);
            }
        }
    }

    public void SaveTo<TDestination>(TDestination destinationInstance, Func<string, string>? propertyNameMutator = null)
    {
        if (propertyNameMutator == null)
        {
            propertyNameMutator = (a) => a;
        }

        IEnumerable<PropertyInfo> connectionProperties = GetSerializableProperties();

        foreach (PropertyInfo property in connectionProperties)
        {
            try
            {
                string expectedPropertyName = propertyNameMutator(property.Name);
                PropertyInfo? propertyFromDestination = typeof(TDestination).GetProperty(expectedPropertyName);

                if (propertyFromDestination == null)
                {
                    throw new SettingsPropertyNotFoundException(
                        $"No property with name '{expectedPropertyName}' found.");
                }

                // ensure value is of correct type
                object? value = Convert.ChangeType(
                    property.GetValue(Instance, null),
                    propertyFromDestination.PropertyType,
                    CultureInfo.InvariantCulture);

                propertyFromDestination.SetValue(destinationInstance, value, null);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(
                    $"Error saving default connectioninfo property {property.Name}",
                    ex);
            }
        }
    }
}
