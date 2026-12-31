using System.ComponentModel;
using System.Globalization;

using mRemoteUG.Connection;
using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

public class EnumTypeConverterTests
{
    private enum Sample
    {
        [System.ComponentModel.Description("The described one")]
        Described = 1,
        Plain = 2
    }

    private static readonly string[] s_someEnumProperties = ["Protocol", "RDPAuthenticationLevel"];

    private readonly MiscTools.EnumTypeConverter _converter = new(typeof(Sample));

    [Test]
    public void AMemberWithADescriptionIsShownAsIt()
    {
        object? shown = _converter.ConvertTo(null, null, Sample.Described, typeof(string));
        Assert.That(shown, Is.EqualTo("The described one"));
    }

    [Test]
    public void AMemberWithoutADescriptionIsShownByName()
    {
        Assert.That(_converter.ConvertTo(null, null, Sample.Plain, typeof(string)), Is.EqualTo("Plain"));
    }

    /// <remarks>
    /// Enum.GetName answers null for a value no member names, and GetField(null) threw
    /// ArgumentNullException out of the property grid.
    /// </remarks>
    [Test]
    public void AValueNoMemberNamesIsShownAsEnumToStringShowsIt()
    {
        Assert.That(_converter.ConvertTo(null, null, (Sample)7, typeof(string)), Is.EqualTo("7"));
    }

    [Test]
    public void AMemberShownByItsDescriptionIsReadBackFromIt()
    {
        Assert.That(_converter.ConvertFrom(null, null, "The described one"), Is.EqualTo(Sample.Described));
    }

    [Test]
    public void AMemberShownByNameIsReadBackFromIt()
    {
        Assert.That(_converter.ConvertFrom(null, null, "Plain"), Is.EqualTo(Sample.Plain));
    }

    /// <summary>
    /// Every enum property of a connection, with the converter the property grid takes for it,
    /// and every member of its enum.
    /// </summary>
    private static IEnumerable<TestCaseData> GridEnumMembers()
    {
        foreach (PropertyDescriptor property in GridEnumProperties())
        {
            foreach (object member in Enum.GetValues(property.PropertyType))
            {
                yield return new TestCaseData(property.Name, member).SetName($"{property.Name}.{member}");
            }
        }
    }

    private static List<PropertyDescriptor> GridEnumProperties()
    {
        return TypeDescriptor.GetProperties(typeof(ConnectionInfo))
                             .Cast<PropertyDescriptor>()
                             .Where(property => property.Converter is MiscTools.EnumTypeConverter)
                             .ToList();
    }

    /// <summary>
    /// The query behind <see cref="GridEnumMembers"/> finds the properties it is meant to, so the
    /// round trip below is not passing over an empty list.
    /// </summary>
    [Test]
    public void EveryEnumPropertyOfAConnectionUsesTheConverter()
    {
        Assert.That(GridEnumProperties().Select(property => property.Name).ToList(),
                    Is.SupersetOf(s_someEnumProperties).And.Count.AtLeast(8));
    }

    /// <summary>
    /// The property grid shows a value with ConvertTo and, when the user picks it, reads it back
    /// with ConvertFrom. Two members sharing a description, or a description ConvertFrom does not
    /// find, would set another value than the one picked, or refuse a valid one.
    /// </summary>
    [TestCaseSource(nameof(GridEnumMembers))]
    public void EveryValueTheGridShowsIsReadBackAsItself(string propertyName, object member)
    {
        TypeConverter converter = TypeDescriptor.GetProperties(typeof(ConnectionInfo))[propertyName]!.Converter;

        string shown = (string)converter.ConvertTo(null, CultureInfo.CurrentCulture, member, typeof(string))!;

        Assert.That(converter.ConvertFrom(null, CultureInfo.CurrentCulture, shown), Is.EqualTo(member));
    }
}
