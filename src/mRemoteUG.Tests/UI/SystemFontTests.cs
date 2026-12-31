using System.Reflection;

using mRemoteUG.UI.Forms;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI;

/// <summary>
/// Guards that the user interface uses the font Windows was asked for, and survives a
/// bigger one.
/// </summary>
/// <remarks>
/// The application used to pin itself to "Segoe UI 8.25pt" in twenty-one places - the
/// Windows 7 default, two thirds of a point smaller than Windows 10 and 11 use, and
/// completely deaf to a user who has chosen a larger UI font. Deleting those assignments is
/// only half the job: nothing stops the next one being added, and nothing checked that the
/// layouts actually cope once the font is not the one they were drawn with.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class SystemFontTests
{
    private static readonly Dictionary<Type, string> s_excluded = new Dictionary<Type, string>
    {
        [typeof(FrmMain)] = "Singleton that builds the entire application shell; constructing " +
                            "it here would run most of the program rather than test a form.",
        [typeof(BaseWindow)] = "A base class, never shown on its own."
    };

    private static IEnumerable<Type> Containers()
    {
        return typeof(FrmMain).Assembly
                              .GetTypes()
                              .Where(t => typeof(ContainerControl).IsAssignableFrom(t))
                              .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition)
                              .Where(t => t.GetConstructor(BindingFlags.Public | BindingFlags.Instance,
                                                           null, Type.EmptyTypes, null) != null)
                              .Where(t => !s_excluded.ContainsKey(t))
                              .OrderBy(t => t.FullName);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    /// No container may pin its own font: it has to be the one Windows chose.
    /// </summary>
    /// <remarks>
    /// This is the guard that keeps "no hardcoded fonts" true. A reintroduced
    /// <c>new Font("Segoe UI", ...)</c> fails here at run time rather than having to be
    /// spotted in review.
    /// </remarks>
    [TestCaseSource(nameof(Containers))]
    public void ContainerUsesTheSystemFont(Type containerType)
    {
        ContainerControl? container = null;
        try
        {
            container = Construct.Instance<ContainerControl>(containerType);

            // Compared against Control.DefaultFont, and on size as well as family. The
            // family alone proves nothing: the font this application used to pin was
            // "Segoe UI 8.25pt", whose family is the system family on every Windows this
            // runs on - only the size gave it away.
            Assert.That(container.Font.Name, Is.EqualTo(Control.DefaultFont.Name),
                        $"{containerType.FullName} pins the font family " +
                        $"\"{container.Font.Name}\" instead of using the system one.");

            Assert.That(container.Font.SizeInPoints,
                        Is.EqualTo(Control.DefaultFont.SizeInPoints).Within(0.01f),
                        $"{containerType.FullName} pins its font at " +
                        $"{container.Font.SizeInPoints}pt instead of the system " +
                        $"{Control.DefaultFont.SizeInPoints}pt.");
        }
        finally
        {
            container?.Dispose();
        }
    }

    /// <summary>
    /// Every control uses the system font family; only style and size may differ.
    /// </summary>
    /// <remarks>
    /// Nothing in the application needs a face other than the one Windows reports any more.
    /// The last exception was the About window's credits and changelog viewers, which were
    /// monospaced so their columns lined up, and they went when that window was replaced by
    /// a task dialog. If a monospaced surface is ever needed again this is the right place to
    /// widen deliberately - <c>FontFamily.GenericMonospace</c> being the nearest thing to a
    /// system token for one - rather than to hardcode a face.
    /// </remarks>
    [TestCaseSource(nameof(Containers))]
    public void NoControlIntroducesAnotherFontFamily(Type containerType)
    {
        ContainerControl? container = null;
        try
        {
            container = Construct.Instance<ContainerControl>(containerType);

            foreach (Control control in Descendants(container))
            {
                Assert.That(control.Font.Name, Is.EqualTo(Control.DefaultFont.Name),
                            $"{containerType.Name}.{control.Name} uses " +
                            $"\"{control.Font.Name}\" rather than the system font family.");
            }
        }
        finally
        {
            container?.Dispose();
        }
    }

    [Test]
    public void TheExclusionListStaysHonest()
    {
        foreach (Type excluded in s_excluded.Keys)
        {
            Assert.That(typeof(FrmMain).Assembly.GetTypes(), Does.Contain(excluded),
                        $"{excluded.FullName} is excluded but no longer exists.");
        }
    }
}
