using mRemoteUG.Tools;

using NUnit.Framework;

namespace mRemoteUG.Tests.Tools;

/// <summary>
/// The layout of the box a dropped Session's Tab shows: every text in full, nothing on top of
/// anything else, and inside the Tab (#515).
/// </summary>
/// <remarks>
/// A second monitor's DPI reaches a child control as a larger font, so 18pt stands in for 9pt at
/// 200%. <c>--selftest --largefont</c> constructs the group under a larger system font as well.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ReconnectGroupTests
{
    private const string LongReason =
        "Remote Desktop can't connect to the remote computer for one of these reasons:\r\n\r\n"
        + "1) Remote access to the server is not enabled\r\n"
        + "2) The remote computer is turned off\r\n"
        + "3) The remote computer is not available on the network\r\n\r\n"
        + "Make sure the remote computer is turned on and connected to the network, and that "
        + "remote access is enabled.";

    private static Form Host(float points, Size size) => new()
    {
        StartPosition = FormStartPosition.Manual,
        Location = new Point(-32000, -32000),
        Opacity = 0,
        FormBorderStyle = FormBorderStyle.None,
        AutoScaleMode = AutoScaleMode.None,
        Font = new Font("Segoe UI", points),
        ClientSize = size
    };

    [Test]
    public void EveryTextIsShownInFullAndNothingOverlaps(
        [Values(9f, 13.5f, 18f, 27f)] float points, [Values] bool offersReconnect, [Values] bool longReason)
    {
        using Form host = Host(points, new Size(1400, 1100));
        host.Show();
        var group = new ReconnectGroup
        {
            Reason = longReason ? LongReason : "Lost.",
            OffersReconnect = offersReconnect
        };
        host.Controls.Add(group);
        Application.DoEvents();

        AssertLaidOut(group);
        Assert.Multiple(() =>
        {
            Assert.That(group.chkReconnectWhenReady.Visible, Is.EqualTo(offersReconnect));
            Assert.That(group.lblServerStatus.Visible, Is.EqualTo(offersReconnect));
            Assert.That(group.lblHint.Visible, Is.EqualTo(!offersReconnect));
            Assert.That(group.lblReason.Height,
                        Is.GreaterThanOrEqualTo(TextHeight(group.lblReason)), "The reason is cut off.");
        });
    }

    /// <summary>The window moves to a monitor of twice the DPI while the group is up.</summary>
    [Test]
    public void AFontThatDoublesWhileTheGroupIsUpIsFollowed()
    {
        using Form host = Host(9f, new Size(1400, 1100));
        host.Show();
        var group = new ReconnectGroup { Reason = LongReason };
        host.Controls.Add(group);
        Application.DoEvents();
        Size before = group.Size;

        using var larger = new Font("Segoe UI", 18f);
        host.Font = larger;
        Application.DoEvents();

        AssertLaidOut(group);
        Assert.That(group.Width, Is.GreaterThan(before.Width * 3 / 2), "The group did not grow with the font.");
        Assert.That(group.lblReason.Height, Is.GreaterThanOrEqualTo(TextHeight(group.lblReason)));
    }

    /// <summary>In a Tab too small for the reason, the reason gives way and Close stays in reach.</summary>
    [TestCase(300, 260)]
    [TestCase(900, 230)]
    public void ASmallTabCutsTheReasonNotTheButtons(int width, int height)
    {
        using Form host = Host(9f, new Size(width, height));
        host.Show();
        var group = new ReconnectGroup { Reason = LongReason };
        host.Controls.Add(group);
        Application.DoEvents();

        AssertLaidOut(group);
        Rectangle close = host.RectangleToClient(
            group.btnClose.Parent!.RectangleToScreen(group.btnClose.Bounds));
        Assert.That(host.ClientRectangle.Contains(close), Is.True, $"Close is at {close}.");

        // And with the room back, the whole reason is.
        host.ClientSize = new Size(1400, 1100);
        Application.DoEvents();
        Assert.That(group.lblReason.Height, Is.GreaterThanOrEqualTo(TextHeight(group.lblReason)));
    }

    [Test]
    public void ItTakesItsColoursFromTheThemeNotFromTheSessionBehindIt()
    {
        using Form host = Host(9f, new Size(800, 600));
        host.BackColor = Color.White;
        host.ForeColor = Color.White;
        host.Show();
        var group = new ReconnectGroup { Reason = "Lost." };
        host.Controls.Add(group);

        Assert.Multiple(() =>
        {
            Assert.That(group.lblReason.BackColor, Is.EqualTo(SystemColors.Control));
            Assert.That(group.lblReason.ForeColor, Is.EqualTo(SystemColors.ControlText));
        });
    }

    /// <summary>
    /// The option is gone. What a <c>user.config</c> still holds for it has no property to land in.
    /// </summary>
    [Test]
    public void TheReconnectOptionIsNoLongerASetting()
    {
        Assert.That(Settings.Default.Properties["ReconnectOnDisconnect"], Is.Null);
    }

    /// <summary>The height the text needs at the label's width, asked of a label with no height limit.</summary>
    private static int TextHeight(Label label)
    {
        using var unlimited = new Label
        {
            AutoSize = true,
            Font = label.Font,
            UseMnemonic = false,
            MaximumSize = new Size(label.Width, 0),
            Text = label.Text
        };
        return unlimited.PreferredHeight;
    }

    private static void AssertLaidOut(ReconnectGroup group)
    {
        Control host = group.Parent!;
        Assert.That(host.ClientRectangle.Contains(group.Bounds), Is.True,
                    $"The group at {group.Bounds} sticks out of {host.ClientRectangle}.");
        foreach (Control container in new Control[] { group, group.grpDisconnected, group.pnlContent,
                                                      group.pnlServerStatus })
        {
            var children = container.Controls.Cast<Control>().Where(c => c.Visible).ToList();
            foreach (Control child in children)
            {
                Assert.That(container.ClientRectangle.Contains(child.Bounds), Is.True,
                            $"{child.Name} at {child.Bounds} is cut off by {container.Name} {container.ClientSize}.");
                foreach (Control other in children.Where(c => c != child))
                {
                    var shared = Rectangle.Intersect(child.Bounds, other.Bounds);
                    Assert.That(shared.Width > 0 && shared.Height > 0, Is.False,
                                $"{child.Name} at {child.Bounds} overlaps {other.Name} at {other.Bounds}.");
                }
            }
        }
    }
}
