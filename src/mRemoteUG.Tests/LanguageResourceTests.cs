using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

using NUnit.Framework;

namespace mRemoteUG.Tests;

/// <summary>
/// The <c>Language</c> string class is generated from <c>Language.resx</c> by the build, and keeps
/// the shape the committed <c>Language.Designer.cs</c> had.
/// </summary>
/// <remarks>
/// ADR-0049. The class name, its namespace, its accessibility and the resource manager's base
/// name are what every call site and the embedded resource depend on, so a change to the
/// <c>EmbeddedResource</c> metadata in <c>mRemoteUG.csproj</c> that moves any of them fails here
/// rather than as a missing string at run time.
/// </remarks>
[TestFixture]
public class LanguageResourceTests
{
    [Test]
    public void AKnownStringHasTheSameValueAsBefore()
    {
        Assert.That(Language.AutomaticReconnectError,
                    Is.EqualTo("An error occurred while trying to reconnect to RDP host '{0}'"));
    }

    [Test]
    public void TheClassKeepsItsNameNamespaceAndAccessibility()
    {
        Type type = typeof(Language);

        Assert.That(type.FullName, Is.EqualTo("mRemoteUG.Language"));
        Assert.That(type.IsPublic, Is.False, "the class is internal; the tests reach it by InternalsVisibleTo");
    }

    [Test]
    public void TheResourceManagerKeepsItsBaseName()
    {
        Assert.That(Language.ResourceManager.BaseName, Is.EqualTo("mRemoteUG.Resources.Language.Language"));
        Assert.That(typeof(Language).Assembly.GetManifestResourceNames(),
                    Does.Contain("mRemoteUG.Resources.Language.Language.resources"));
    }

    [Test]
    public void EveryStringInTheResxIsAMemberOfTheClass()
    {
        // The point of generating the class: a string added to the .resx alone is usable in code.
        string[] members = typeof(Language)
                           .GetProperties(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                           .Where(property => property.PropertyType == typeof(string))
                           .Select(property => property.Name)
                           .ToArray();

        string[] names = ResxStringNames();

        Assert.That(names, Is.Not.Empty);
        Assert.That(members, Is.EquivalentTo(names));
    }

    [Test]
    public void TheClassIsNotCommitted()
    {
        string designer = Path.Combine(LanguageDirectory(), "Language.Designer.cs");

        Assert.That(File.Exists(designer), Is.False,
                    $"{designer} exists. The build generates the Language class from Language.resx " +
                    "(ADR-0049), so a committed copy would declare it twice.");
    }

    private static string[] ResxStringNames()
    {
        var resx = XDocument.Load(Path.Combine(LanguageDirectory(), "Language.resx"));

        // String entries carry no type attribute; a file reference or a serialized object does.
        return resx.Descendants("data")
                   .Where(data => data.Attribute("type") is null && data.Attribute("mimetype") is null)
                   .Select(data => (string?)data.Attribute("name") ?? "")
                   .ToArray();
    }

    private static string LanguageDirectory([CallerFilePath] string sourceFilePath = "")
    {
        string testsDirectory = Path.GetDirectoryName(sourceFilePath)
                             ?? throw new InvalidOperationException("Could not locate the test source.");
        string directory = Path.GetFullPath(
            Path.Combine(testsDirectory, "..", "mRemoteUG", "Resources", "Language"));

        Assert.That(Directory.Exists(directory), Is.True, $"Could not find {directory}.");
        return directory;
    }
}
