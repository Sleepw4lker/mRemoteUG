using System.Diagnostics;

using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

public class PuttyPathProviderTests
{
    private const string PathVariable = "PATH";

    // Rebuilt per test in Setup: what the test may change, and a fresh temp file.
    private string _originalCustomPuttyPath = null!;
    private string? _originalPathVariable;
    private string _existingFile = null!;
    private string? _puttyDirectory;

    [SetUp]
    public void Setup()
    {
        _originalCustomPuttyPath = mRemoteUG.Settings.Default.CustomPuttyPath;
        _originalPathVariable = Environment.GetEnvironmentVariable(PathVariable);
        _existingFile = Path.GetTempFileName();
        PuttyPathProvider.InvalidateDiscoveryCache();
    }

    [TearDown]
    public void Teardown()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = _originalCustomPuttyPath;
        Environment.SetEnvironmentVariable(PathVariable, _originalPathVariable);
        PuttyPathProvider.InvalidateDiscoveryCache();
        if (File.Exists(_existingFile))
        {
            File.Delete(_existingFile);
        }

        if (_puttyDirectory != null)
        {
            try { Directory.Delete(_puttyDirectory, true); } catch (IOException) { }
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void AnUnsetPathIsNotConfigured(string configured)
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = configured;

        Assert.That(PuttyPathProvider.ConfiguredPath, Is.Empty);
    }

    [Test]
    public void TheConfiguredPathIsTrimmed()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = $"  {_existingFile}  ";

        Assert.That(PuttyPathProvider.ConfiguredPath, Is.EqualTo(_existingFile));
    }

    [Test]
    public void AnExistingConfiguredPuttyIsUsable()
    {
        string putty = PutPuttyInFreshDirectory("PuTTY", 0, 85);
        mRemoteUG.Settings.Default.CustomPuttyPath = putty;

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.IsUsable, Is.True);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Is.Null);
            Assert.That(PuttyPathProvider.ResolvedPath, Is.EqualTo(putty));
        });
    }

    /// <summary>
    /// The SSH password reaches PuTTY only through -pwfile (#291), so a build that cannot read one
    /// is refused for every connection, before anything is started.
    /// </summary>
    [TestCase("PuTTY", 0, 76, "PuTTY 0.76.0.0", "PuTTY 0.77")]
    [TestCase("PuTTYNG", 0, 77, "PuTTYNG 0.77.0.0", "PuTTYNG 0.78")]
    [TestCase("PuTTYNG", 0, 76, "PuTTYNG 0.76.0.0", "PuTTYNG 0.78")]
    public void AConfiguredPuttyTooOldIsRefusedNamingTheVersionFoundAndTheMinimum(
        string internalName, int major, int minor, string found, string minimum)
    {
        string putty = PutPuttyInFreshDirectory(internalName, major, minor);
        mRemoteUG.Settings.Default.CustomPuttyPath = putty;

        string? reason = PuttyPathProvider.GetUnusableReason();

        Assert.That(reason, Is.Not.Null);
        Assert.That(reason, Does.Contain(putty));
        Assert.That(reason, Does.Contain(found));
        Assert.That(reason, Does.Contain(minimum + " or later"));
        Assert.That(reason, Does.Contain("Update PuTTY"));
    }

    [TestCase("PuTTY", 0, 77)]
    [TestCase("PuTTY", 0, 85)]
    [TestCase("PuTTYNG", 0, 78)]
    [TestCase("PuTTYNG", 0, 85)]
    public void AConfiguredPuttyAtOrAboveTheMinimumIsUsable(string internalName, int major, int minor)
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = PutPuttyInFreshDirectory(internalName, major, minor);

        Assert.That(PuttyPathProvider.GetUnusableReason(), Is.Null);
    }

    /// <summary>
    /// The check a connect makes reads the executable's version resource once and takes the
    /// shim test, the build and its version from that one read (#386). It used to read it once
    /// for the shim test, up to six times for the build and once more for the version.
    /// </summary>
    [TestCase("PuTTY", 0, 85, PuttyTypeDetector.PuttyType.Putty)]
    [TestCase("PuTTY", 0, 76, PuttyTypeDetector.PuttyType.Putty)]
    [TestCase("PuTTYNG", 0, 85, PuttyTypeDetector.PuttyType.PuttyNg)]
    public void TheCheckReadsTheVersionResourceOnce(
        string internalName, int major, int minor, PuttyTypeDetector.PuttyType type)
    {
        string putty = PutPuttyInFreshDirectory(internalName, major, minor);
        mRemoteUG.Settings.Default.CustomPuttyPath = putty;
        var reads = new List<string>();

        PuttyPathProvider.PuttyCheck check = PuttyPathProvider.Check(path =>
        {
            reads.Add(path);
            return FileVersionInfo.GetVersionInfo(path);
        });

        Assert.Multiple(() =>
        {
            Assert.That(reads, Is.EqualTo(new[] { putty }));
            Assert.That(check.Path, Is.EqualTo(putty));
            Assert.That(check.Type, Is.EqualTo(type));
            Assert.That(check.UnusableReason, Is.EqualTo(PuttyPathProvider.GetUnusableReason()));
        });
    }

    /// <summary>The Options page and the self-test ask for the build alone: one read as well.</summary>
    [Test]
    public void TheBuildAloneIsTakenFromOneRead()
    {
        string putty = PutPuttyInFreshDirectory("PuTTY", 0, 85);
        int reads = 0;

        PuttyTypeDetector.PuttyType type = PuttyTypeDetector.GetPuttyType(putty, path =>
        {
            reads++;
            return FileVersionInfo.GetVersionInfo(path);
        });

        Assert.Multiple(() =>
        {
            Assert.That(type, Is.EqualTo(PuttyTypeDetector.PuttyType.Putty));
            Assert.That(reads, Is.EqualTo(1));
        });
    }

    /// <summary>An empty file carries no version resource: it is not recognised as PuTTY at all.</summary>
    [Test]
    public void AnExistingFileThatIsNotRecognisedAsPuttyIsRefused()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = _existingFile;

        string? reason = PuttyPathProvider.GetUnusableReason();

        Assert.That(reason, Is.Not.Null);
        Assert.That(reason, Does.Contain(_existingFile));
        Assert.That(reason, Does.Contain("not recognised as PuTTY"));
        Assert.That(reason, Does.Contain("PuTTY 0.77 or later, or PuTTYNG 0.78 or later"));
    }

    [TestCase(PuttyTypeDetector.PuttyType.Putty, 0, 76, false)]
    [TestCase(PuttyTypeDetector.PuttyType.Putty, 0, 77, true)]
    [TestCase(PuttyTypeDetector.PuttyType.Putty, 0, 85, true)]
    [TestCase(PuttyTypeDetector.PuttyType.Putty, 1, 0, true)]
    [TestCase(PuttyTypeDetector.PuttyType.PuttyNg, 0, 77, false)]
    [TestCase(PuttyTypeDetector.PuttyType.PuttyNg, 0, 78, true)]
    [TestCase(PuttyTypeDetector.PuttyType.PuttyNg, 0, 85, true)]
    [TestCase(PuttyTypeDetector.PuttyType.Kitty, 0, 85, false)]
    [TestCase(PuttyTypeDetector.PuttyType.Xming, 0, 85, false)]
    [TestCase(PuttyTypeDetector.PuttyType.Unknown, 0, 85, false)]
    public void OnlyPuttyFrom077AndPuttyNgFrom078AreSupported(
        PuttyTypeDetector.PuttyType type, int major, int minor, bool supported)
    {
        string? reason = PuttyPathProvider.GetUnsupportedBuildReason(@"C:\Tools\putty.exe", type,
            new Version(major, minor, 0, 0));

        Assert.That(reason, supported ? Is.Null : Is.Not.Null.And.Contain(@"C:\Tools\putty.exe"));
    }

    [TestCase(PuttyTypeDetector.PuttyType.Putty, "PuTTY with no readable version")]
    [TestCase(PuttyTypeDetector.PuttyType.PuttyNg, "PuTTYNG with no readable version")]
    [TestCase(PuttyTypeDetector.PuttyType.Kitty, "is KiTTY.")]
    [TestCase(PuttyTypeDetector.PuttyType.Unknown, "is not recognised as PuTTY.")]
    public void ABuildWhoseVersionCannotBeReadIsRefused(PuttyTypeDetector.PuttyType type, string says)
    {
        string? reason = PuttyPathProvider.GetUnsupportedBuildReason(@"C:\Tools\putty.exe", type, null);

        Assert.That(reason, Does.Contain(says));
    }

    [Test]
    public void AMissingConfiguredFileReportsWhyItCannotBeUsed()
    {
        string missing = Path.Combine(Path.GetTempPath(), "definitely-not-here-putty.exe");
        mRemoteUG.Settings.Default.CustomPuttyPath = missing;

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.IsUsable, Is.False);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Does.Contain(missing));
        });
    }

    [Test]
    public void AMalformedPathIsRejectedRatherThanThrowing()
    {
        // Path.GetDirectoryName throws on invalid characters; callers must not see that.
        mRemoteUG.Settings.Default.CustomPuttyPath = "C:\\|not|a|path";

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.IsUsable, Is.False);
            Assert.That(PuttyPathProvider.ResolvedDirectory, Is.Null);
        });
    }

    [Test]
    public void ResolvedDirectoryIsTheFolderHoldingTheExecutable()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = _existingFile;

        Assert.That(PuttyPathProvider.ResolvedDirectory, Is.EqualTo(Path.GetDirectoryName(_existingFile)));
    }

    [Test]
    public void ResolvedDirectoryIsNullWhenNoPuttyIsAvailable()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = "";

        // Discovery may legitimately find a PuTTY on this machine; only assert the
        // contract that a directory is returned exactly when a path was resolved.
        string resolved = PuttyPathProvider.ResolvedPath;
        if (resolved.Length == 0)
        {
            Assert.That(PuttyPathProvider.ResolvedDirectory, Is.Null);
        }
        else
        {
            Assert.That(PuttyPathProvider.ResolvedDirectory, Is.Not.Null);
        }
    }

    [Test]
    public void WithoutAConfiguredPathAPuttyOnPathIsUsed()
    {
        AssumeNoPuttyBesideTheApplication();
        mRemoteUG.Settings.Default.CustomPuttyPath = "";
        string putty = PutPuttyOnPath();

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.ResolvedPath, Is.EqualTo(putty));
            Assert.That(PuttyPathProvider.IsUsable, Is.True);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Is.Null);
        });
    }

    [Test]
    public void WithNothingConfiguredAndNothingFoundTheReasonIsThatNothingIsConfigured()
    {
        AssumeNoPuttyBesideTheApplication();
        mRemoteUG.Settings.Default.CustomPuttyPath = "";
        Environment.SetEnvironmentVariable(PathVariable, null);

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.ResolvedPath, Is.Empty);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Is.EqualTo(Language.strPuttyPathNotConfigured));
        });
    }

    /// <summary>
    /// Discovery costs two File.Exists calls per PATH entry, so it runs once until the options
    /// page asks for it again.
    /// </summary>
    [Test]
    public void DiscoveryIsNotRepeatedUntilItsCacheIsInvalidated()
    {
        AssumeNoPuttyBesideTheApplication();
        mRemoteUG.Settings.Default.CustomPuttyPath = "";
        string putty = PutPuttyOnPath();
        Assert.That(PuttyPathProvider.ResolvedPath, Is.EqualTo(putty));

        Environment.SetEnvironmentVariable(PathVariable, null);
        string cached = PuttyPathProvider.ResolvedPath;
        PuttyPathProvider.InvalidateDiscoveryCache();

        Assert.Multiple(() =>
        {
            Assert.That(cached, Is.EqualTo(putty), "Discovery ran again without being asked to.");
            Assert.That(PuttyPathProvider.ResolvedPath, Is.Empty, "Invalidating the cache did not probe again.");
        });
    }

    /// <summary>
    /// A launcher shim starts the real PuTTY in another process and exits, so connecting through
    /// one can never find a window, and the PuTTY it started stays behind, logged in, after the
    /// connect fails (#250). It is refused before anything is started.
    /// </summary>
    [Test]
    public void AConfiguredLauncherShimIsRefusedAndNamed()
    {
        string shim = PutShimInFreshDirectory();
        mRemoteUG.Settings.Default.CustomPuttyPath = shim;

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.IsLauncherShim(shim), Is.True);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Does.Contain(shim));
        });
    }

    [Test]
    public void ALauncherShimFoundOnPathIsRefusedAndNamed()
    {
        AssumeNoPuttyBesideTheApplication();
        mRemoteUG.Settings.Default.CustomPuttyPath = "";
        string shim = PutShimInFreshDirectory();
        Environment.SetEnvironmentVariable(PathVariable, _puttyDirectory);
        PuttyPathProvider.InvalidateDiscoveryCache();

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.ResolvedPath, Is.EqualTo(shim));
            Assert.That(PuttyPathProvider.GetUnusableReason(), Does.Contain(shim));
        });
    }

    /// <summary>The check reads the version resource; an ordinary executable must still pass it.</summary>
    [Test]
    public void AnExecutableThatIsNotAShimIsNotTakenForOne()
    {
        _puttyDirectory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_puttyDirectory);
        string putty = Path.Combine(_puttyDirectory, "putty.exe");
        LauncherShimStub.WritePutty(putty, "PuTTY", 0, 85);
        mRemoteUG.Settings.Default.CustomPuttyPath = putty;

        Assert.Multiple(() =>
        {
            Assert.That(PuttyPathProvider.IsLauncherShim(putty), Is.False);
            Assert.That(PuttyPathProvider.GetUnusableReason(), Is.Null);
        });
    }

    [Test]
    public void AFileWithoutAVersionResourceIsNotAShim()
    {
        Assert.That(PuttyPathProvider.IsLauncherShim(_existingFile), Is.False);
    }

    /// <summary>
    /// Xming's PuTTY carries PuTTY's InternalName and says Xming only in its ProductVersion; a
    /// stock PuTTY says nothing of the kind there.
    /// </summary>
    [TestCase("Xming PuTTY 0.85", PuttyTypeDetector.PuttyType.Xming)]
    [TestCase("Release 0.85", PuttyTypeDetector.PuttyType.Putty)]
    public void XmingIsToldApartByItsProductVersion(string productVersion, PuttyTypeDetector.PuttyType expected)
    {
        string putty = FreshPuttyPath();
        LauncherShimStub.WritePutty(putty, "PuTTY", 0, 85, productVersion);

        Assert.That(PuttyTypeDetector.GetPuttyType(putty), Is.EqualTo(expected));
    }

    /// <summary>A development snapshot carries no release number, which reads as unknown rather than as 0.0.</summary>
    [Test]
    public void AVersionOfAllZeroesIsUnknown()
    {
        string putty = FreshPuttyPath();
        LauncherShimStub.WritePutty(putty, "PuTTY", 0, 0);

        Assert.Multiple(() =>
        {
            Assert.That(PuttyTypeDetector.GetPuttyType(putty), Is.EqualTo(PuttyTypeDetector.PuttyType.Putty));
            Assert.That(PuttyTypeDetector.GetPuttyVersion(putty), Is.Null);
        });
    }

    [Test]
    public void TheBuildOfAMissingFileIsUnknown()
    {
        string missing = FreshPuttyPath();

        Assert.That(PuttyTypeDetector.GetPuttyType(missing), Is.EqualTo(PuttyTypeDetector.PuttyType.Unknown));
    }

    [Test]
    public void ABareFileNameHasNoDirectory()
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = "putty.exe";

        Assert.That(PuttyPathProvider.ResolvedDirectory, Is.Null);
    }

    /// <summary>
    /// An invalid character counts wherever it is, the very first position included, and in the
    /// file name as well as in the path.
    /// </summary>
    [TestCase(@"|C:\Tools\putty.exe")]
    [TestCase(@"C:\Tools\?putty.exe")]
    public void AnInvalidCharacterAtTheStartMakesThePathMalformed(string configured)
    {
        mRemoteUG.Settings.Default.CustomPuttyPath = configured;

        Assert.That(PuttyPathProvider.ResolvedDirectory, Is.Null);
    }

    /// <summary>
    /// A PATH holding only a fresh directory with a putty.exe that reads as PuTTY 0.85 in it, so
    /// discovery has exactly one place to find PuTTY outside the application's own directory.
    /// </summary>
    private string PutPuttyOnPath()
    {
        string putty = PutPuttyInFreshDirectory("PuTTY", 0, 85);
        Environment.SetEnvironmentVariable(PathVariable, _puttyDirectory);
        PuttyPathProvider.InvalidateDiscoveryCache();
        return putty;
    }

    /// <summary>A putty.exe in a fresh directory whose version resource names the build and version.</summary>
    private string PutPuttyInFreshDirectory(string internalName, int major, int minor)
    {
        _puttyDirectory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_puttyDirectory);
        string putty = Path.Combine(_puttyDirectory, "putty.exe");
        LauncherShimStub.WritePutty(putty, internalName, major, minor);
        // Guards the fixture itself, as for the shim: a stub that did not read back as the build
        // and version asked for would make these tests pass or fail for the wrong reason.
        Assert.That(PuttyTypeDetector.GetPuttyVersion(putty), Is.EqualTo(new Version(major, minor, 0, 0)));
        return putty;
    }

    /// <summary>The path of a putty.exe, not yet written, in a fresh directory removed by Teardown.</summary>
    private string FreshPuttyPath()
    {
        _puttyDirectory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_puttyDirectory);
        return Path.Combine(_puttyDirectory, "putty.exe");
    }

    /// <summary>A putty.exe in a fresh directory that identifies itself as a Chocolatey shim.</summary>
    private string PutShimInFreshDirectory()
    {
        _puttyDirectory = Path.Combine(Path.GetTempPath(), "mRemoteUG.Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_puttyDirectory);
        string shim = Path.Combine(_puttyDirectory, "putty.exe");
        LauncherShimStub.Write(shim, LauncherShimStub.ChocolateyShimDescription);
        // Guards the fixture itself: without this, a stub that failed to identify as a shim
        // would make the refusal tests fail for the wrong reason.
        Assert.That(FileVersionInfo.GetVersionInfo(shim).FileDescription,
                    Is.EqualTo(LauncherShimStub.ChocolateyShimDescription));
        return shim;
    }

    /// <summary>Discovery looks beside the application before PATH; these tests need it empty.</summary>
    private static void AssumeNoPuttyBesideTheApplication()
    {
        string home = mRemoteUG.App.Info.GeneralAppInfo.HomePath ?? string.Empty;
        Assume.That(File.Exists(Path.Combine(home, "putty.exe")) || File.Exists(Path.Combine(home, "PuTTYNG.exe")),
                    Is.False, "A PuTTY sits beside the test host.");
    }
}
