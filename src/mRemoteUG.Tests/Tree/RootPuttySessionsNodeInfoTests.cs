using mRemoteUG.Tree.Root;

using NUnit.Framework;


namespace mRemoteUG.Tests.Tree;

public class RootPuttySessionsNodeInfoTests
{
    private bool _storedExpanded;

    [SetUp]
    public void Setup()
    {
        _storedExpanded = Settings.Default.PuttySavedSessionsExpanded;
    }

    [TearDown]
    public void TearDown()
    {
        Settings.Default.PuttySavedSessionsExpanded = _storedExpanded;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ANewRootStartsExpandedAsTheSettingRemembers(bool remembered)
    {
        Settings.Default.PuttySavedSessionsExpanded = remembered;

        var root = new RootPuttySessionsNodeInfo();

        Assert.That(root.IsExpanded, Is.EqualTo(remembered));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ExpandingOrCollapsingTheRootIsRemembered(bool expanded)
    {
        Settings.Default.PuttySavedSessionsExpanded = !expanded;
        var root = new RootPuttySessionsNodeInfo();

        root.IsExpanded = expanded;

        Assert.That(Settings.Default.PuttySavedSessionsExpanded, Is.EqualTo(expanded));
    }
}
