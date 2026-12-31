using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Config.Settings;
using mRemoteUG.Tests.TestHelpers;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.UI.Window;

/// <summary>What is kept of the main window's layout from one start to the next.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001", Justification = "[TearDown] disposes both after every test.")]
public class ConnectionsTabSettingsTests
{
    private SettingsSnapshot _settings = null!;
    private TreeTabPage _tab = null!;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        Settings.Default.ResetPanels = false;
        _tab = new TreeTabPage { Size = new Size(2000, 600) };
        _tab.CreateControl();
    }

    [TearDown]
    public void TearDown()
    {
        _tab.Dispose();
        _settings.Dispose();
    }

    [Test]
    public void TheSplitterComesBackWhereItWas()
    {
        _tab.TreeSharePermille = 640;
        ConnectionsTabSettings.Save(_tab);
        // Another window size, and as well another scaling: only the share is kept.
        using var next = new TreeTabPage { Size = new Size(1000, 600) };

        ConnectionsTabSettings.Restore(next);

        Assert.That(next.TreeSharePermille, Is.EqualTo(640).Within(1));
    }

    [TestCase(0, TestName = "Nothing stored yet: the default")]
    [TestCase(-5, TestName = "A negative share: the default")]
    [TestCase(1000, TestName = "A share that leaves the config nothing: the default")]
    [TestCase(int.MaxValue, TestName = "A share past every width: the default")]
    public void AnUnusableShareIsNotRestored(int stored)
    {
        _tab.TreeSharePermille = 640;
        Settings.Default.ConnectionsTabTreeSharePermille = stored;

        ConnectionsTabSettings.Restore(_tab);

        Assert.That(_tab.TreeSharePermille, Is.EqualTo(TreeTabPage.DefaultTreeSharePermille).Within(1));
    }

    /// <summary>What <c>--resetpanels</c> is for.</summary>
    [Test]
    public void ResetPanelsIgnoresTheStoredShare()
    {
        Settings.Default.ConnectionsTabTreeSharePermille = 640;
        Settings.Default.ResetPanels = true;

        ConnectionsTabSettings.Restore(_tab);

        Assert.That(_tab.TreeSharePermille, Is.EqualTo(TreeTabPage.DefaultTreeSharePermille).Within(1));
    }

    [Test]
    public void APageWithoutRoomKeepsWhatIsStored()
    {
        Settings.Default.ConnectionsTabTreeSharePermille = 640;
        _tab.Size = new Size(20, 20);

        ConnectionsTabSettings.Save(_tab);

        Assert.That(Settings.Default.ConnectionsTabTreeSharePermille, Is.EqualTo(640));
    }

    /// <summary>
    /// What an earlier version stored about the notifications panel (#517) and the left column (#518)
    /// is no longer a setting, so a value left in <c>user.config</c> is not read, and Options cannot
    /// save it again.
    /// </summary>
    /// <remarks>
    /// The settings provider looks up the values of the settings that exist, and never at what else
    /// the file holds.
    /// </remarks>
    [Test]
    public void WhatWasStoredAboutARemovedPanelIsNoLongerASetting(
        [Values("MainLayoutNotificationsSharePermille", "MainLayoutShowNotifications",
                "MainLayoutNotificationsOverlay", "SwitchToMCOnInformation", "SwitchToMCOnWarning",
                "SwitchToMCOnError", "NotificationPanelWriterWriteDebugMsgs",
                "NotificationPanelWriterWriteInfoMsgs", "NotificationPanelWriterWriteWarningMsgs",
                "NotificationPanelWriterWriteErrorMsgs", "PopupMessageWriterWriteDebugMsgs",
                "PopupMessageWriterWriteInfoMsgs", "PopupMessageWriterWriteWarningMsgs",
                "PopupMessageWriterWriteErrorMsgs", "MainLayoutLeftColumnWidth",
                "MainLayoutTreeSharePermille", "MainLayoutShowTree", "MainLayoutShowConfig",
                "MainLayoutLeftColumnAutoHide")]
        string name)
    {
        Assert.That(Settings.Default.Properties[name], Is.Null);
    }
}
