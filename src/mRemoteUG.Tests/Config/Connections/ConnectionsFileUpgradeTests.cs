using mRemoteUG.Config.Connections;

using NUnit.Framework;

namespace mRemoteUG.Tests.Config.Connections;

/// <summary>
/// What happens to a 2.9 file when it is opened (ADR-0051, "Migration"), from the most specific
/// rule to the least: "Never for this file", then the policy in Options.
/// </summary>
public class ConnectionsFileUpgradeTests
{
    private const string File1 = @"C:\Profiles\someone\confCons.xml";
    private const string File2 = @"D:\Shared\team.xml";

    [TestCase("Ask", ConnectionsFileUpgradePolicy.Ask)]
    [TestCase("Automatically", ConnectionsFileUpgradePolicy.Automatically)]
    [TestCase("Never", ConnectionsFileUpgradePolicy.Never)]
    [TestCase("never", ConnectionsFileUpgradePolicy.Never)]
    [TestCase("", ConnectionsFileUpgradePolicy.Ask)]
    [TestCase("Sometimes", ConnectionsFileUpgradePolicy.Ask)]
    [TestCase("1", ConnectionsFileUpgradePolicy.Ask)]
    [TestCase(null, ConnectionsFileUpgradePolicy.Ask)]
    public void ThePolicySettingIsReadByNameAndAnythingElseIsAsk(string? setting, ConnectionsFileUpgradePolicy expected)
    {
        Assert.That(ConnectionsFileUpgrade.ParsePolicy(setting), Is.EqualTo(expected));
    }

    [TestCase(ConnectionsFileUpgradePolicy.Ask, ConnectionsFileUpgradeDecision.Ask)]
    [TestCase(ConnectionsFileUpgradePolicy.Automatically, ConnectionsFileUpgradeDecision.Upgrade)]
    [TestCase(ConnectionsFileUpgradePolicy.Never, ConnectionsFileUpgradeDecision.Keep)]
    public void WithoutNeverForThisFileThePolicyDecides(
        ConnectionsFileUpgradePolicy policy, ConnectionsFileUpgradeDecision expected)
    {
        Assert.That(ConnectionsFileUpgrade.Decide(File1, policy, ""), Is.EqualTo(expected));
    }

    [TestCase(ConnectionsFileUpgradePolicy.Ask)]
    [TestCase(ConnectionsFileUpgradePolicy.Automatically)]
    [TestCase(ConnectionsFileUpgradePolicy.Never)]
    public void NeverForThisFileWinsOverEveryPolicy(ConnectionsFileUpgradePolicy policy)
    {
        string never = ConnectionsFileUpgrade.RememberNever(File1, "");

        Assert.That(ConnectionsFileUpgrade.Decide(File1, policy, never),
                    Is.EqualTo(ConnectionsFileUpgradeDecision.Keep));
    }

    [Test]
    public void NeverIsRememberedPerPathIgnoringCaseAndSpelling()
    {
        string never = ConnectionsFileUpgrade.RememberNever(File1, "");

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(File1, never), Is.True);
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(File1.ToUpperInvariant(), never), Is.True);
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(@"C:\Profiles\someone\.\confCons.xml", never), Is.True);
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(File2, never), Is.False);
        });
    }

    [Test]
    public void RememberingSeveralFilesKeepsEachOnce()
    {
        string never = ConnectionsFileUpgrade.RememberNever(File1, "");
        never = ConnectionsFileUpgrade.RememberNever(File2, never);
        never = ConnectionsFileUpgrade.RememberNever(File1.ToUpperInvariant(), never);

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(File1, never), Is.True);
            Assert.That(ConnectionsFileUpgrade.IsNeverUpgraded(File2, never), Is.True);
            Assert.That(never.Split('|'), Has.Length.EqualTo(2));
        });
    }

    [Test]
    public void TheCopyFolderIsASubfolderNextToTheFile()
    {
        Assert.That(ConnectionsFileUpgrade.CopyFolder(File1), Is.EqualTo(@"C:\Profiles\someone\pre-3.0"));
    }
}
