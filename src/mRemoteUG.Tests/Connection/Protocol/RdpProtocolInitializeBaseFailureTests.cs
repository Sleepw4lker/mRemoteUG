using System.Diagnostics.CodeAnalysis;

using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.UI.Window;

using NUnit.Framework;

namespace mRemoteUG.Tests.Connection.Protocol;

/// <summary>
/// When <c>ProtocolBase.Initialize</c> fails, <c>RdpProtocol.Initialize</c> fails with it and
/// creates no RDP control (#388).
/// </summary>
/// <remarks>
/// The base fails here the way it does in the application: its interface control is not on a tab.
/// <c>RdpProtocol.Initialize</c> used to ignore that result and go on to create and configure the
/// ActiveX control anyway. Nothing created means nothing for the teardown to park (ADR-0005), so the
/// test checks that the placeholder is still the hosted control and no <c>AxHost</c> exists.
/// </remarks>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SuppressMessage("Design", "CA1001",
    Justification = "[TearDown] disposes _window and _protocol's control after every test. "
        + "NUnit would dispose an IDisposable fixture once, after its last test.")]
public class RdpProtocolInitializeBaseFailureTests
{
    private ConnectionWindow _window = null!;
    private ConnectionTabPage _tabPage = null!;
    private InterfaceControl _interfaceControl = null!;
    private Probe _protocol = null!;

    [SetUp]
    public void Setup()
    {
        _window = new ConnectionWindow();
        _window.Show();
        var info = new ConnectionInfo { Name = "server388", Hostname = "127.0.0.88" };
        _tabPage = _window.AddConnectionTab(info)
            ?? throw new AssertionException("AddConnectionTab returned no tab page.");
        _protocol = new Probe();
        _interfaceControl = new InterfaceControl(_tabPage, _protocol, info);
        _protocol.InterfaceControl = _interfaceControl;

        // Off the tab: ProtocolBase.Initialize throws "not on a tab" into its catch and returns false.
        _interfaceControl.Parent = null;
    }

    [TearDown]
    public void TearDown()
    {
        if (_protocol?.Hosted is AxHost leftOver)
        {
            leftOver.Dispose();
        }

        _interfaceControl?.Dispose();
        _window?.Dispose();
    }

    [Test]
    public void InitializeFailsAndCreatesNoRdpControlWhenTheBaseFails()
    {
        bool initialized = _protocol.Initialize();

        Assert.Multiple(() =>
        {
            Assert.That(initialized, Is.False, "Initialize succeeded although ProtocolBase.Initialize failed.");
            Assert.That(_protocol.Hosted, Is.Not.InstanceOf<AxHost>(),
                        "An RDP control was created although ProtocolBase.Initialize failed.");
            Assert.That(Descendants(_interfaceControl).OfType<AxHost>(), Is.Empty,
                        "An RDP control was left hosted in the interface control.");
            Assert.That(Descendants(_tabPage).OfType<AxHost>(), Is.Empty,
                        "An RDP control was left hosted on the tab.");
        });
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

    /// <summary>Exposes the hosted control, which <c>ProtocolBase</c> keeps protected.</summary>
    private sealed class Probe : RdpProtocol
    {
        public Control? Hosted => Control;
    }
}
