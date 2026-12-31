using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using mRemoteUG.App;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Container;
using mRemoteUG.Messages;
using mRemoteUG.UI.Layout;
using mRemoteUG.UI.Window;


namespace mRemoteUG.Connection;

public class ConnectionInitiator : IConnectionInitiator
{
    private readonly List<string> _activeConnections = new List<string>();

    /// <summary>
    /// List of unique IDs of the currently active connections
    /// </summary>
    public IEnumerable<string> ActiveConnections => _activeConnections;

    public void OpenConnection(ContainerInfo containerInfo, ConnectionInfo.Force force = ConnectionInfo.Force.None)
    {
        // One box for everything in the folder that cannot be opened
        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();
        foreach (ConnectionInfo child in containerInfo.Children)
        {
            if (child is ContainerInfo childAsContainer)
            {
                OpenConnection(childAsContainer, force);
            }
            else
            {
                Open(child, force);
            }
        }
    }

    public void OpenConnection(ConnectionInfo connectionInfo)
    {
        try
        {
            OpenConnection(connectionInfo, ConnectionInfo.Force.None);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strConnectionOpenFailed, ex, MessageBoxKind.UserAction, OpenFailedHeading(connectionInfo));
        }
    }

    public void OpenConnection(ConnectionInfo connectionInfo, ConnectionInfo.Force force)
    {
        try
        {
            Open(connectionInfo, force);
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strConnectionOpenFailed, ex, MessageBoxKind.UserAction, OpenFailedHeading(connectionInfo));
        }
    }

    public bool SwitchToOpenConnection(ConnectionInfo connectionInfo)
    {
        InterfaceControl? interfaceControl = FindConnectionContainer(connectionInfo);
        if (interfaceControl == null)
        {
            return false;
        }

        interfaceControl.FindForm()?.Focus();

        // The tab is selected only when the control still sits on one; a control already
        // taken off its tab has no tab to bring forward.
        if (interfaceControl.Parent is ConnectionTabPage { Parent: SessionPages pages } tab)
        {
            pages.SelectedTab = tab;
        }

        return true;
    }

    /// <summary>The line above the reason in the box about a Connection that could not be opened.</summary>
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static string OpenFailedHeading(ConnectionInfo connectionInfo)
    {
        ArgumentNullException.ThrowIfNull(connectionInfo);
        return string.Format(CultureInfo.CurrentCulture, Language.strCouldNotOpenConnection, connectionInfo.Name);
    }

    #region Private
    private void Open(ConnectionInfo connectionInfo, ConnectionInfo.Force force)
    {
        // Creating the RDP control pumps messages; a box must not open in there
        using IDisposable oneBox = Runtime.MessageCollector.HoldMessageBoxes();
        bool inBackground = force.HasFlag(ConnectionInfo.Force.InBackground);
        try
        {
            if (connectionInfo.Hostname == "")
            {
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg,
                    Language.strConnectionOpenFailedNoHostname,
                    MessageBoxKind.UserAction,
                    OpenFailedHeading(connectionInfo));
                return;
            }

            if ((force & ConnectionInfo.Force.DoNotJump) != ConnectionInfo.Force.DoNotJump)
            {
                if (inBackground
                        ? FindConnectionContainer(connectionInfo) != null
                        : SwitchToOpenConnection(connectionInfo))
                {
                    return;
                }
            }

            ProtocolBase? newProtocol = ProtocolFactory.CreateProtocol(connectionInfo);
            if (newProtocol == null)
            {
                return;
            }

            ConnectionWindow window = Runtime.SessionWindow
                ?? throw new InvalidOperationException("The main form has no session window yet.");
            if (!inBackground)
            {
                window.Focus();
            }

            ConnectionTabPage tab = SetConnectionContainer(connectionInfo, window, inBackground);
            newProtocol.Closed += window.OnProtocolClosed;
            SetConnectionEventHandlers(newProtocol);
            BuildConnectionInterfaceController(connectionInfo, newProtocol, tab);

            newProtocol.Force = force;

            try
            {
                if (newProtocol.Initialize() == false || newProtocol.Connect() == false)
                {
                    newProtocol.Close();
                    return;
                }
            }
            finally
            {
                if (inBackground)
                {
                    window.FinishBackgroundOpen(tab, newProtocol);
                }
            }

            connectionInfo.OpenConnections.Add(newProtocol);
            _activeConnections.Add(connectionInfo.ConstantID);
            window.UpdateSelectedConnection();
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(
                Language.strConnectionOpenFailed, ex, MessageBoxKind.UserAction, OpenFailedHeading(connectionInfo));
        }
    }

    private static InterfaceControl? FindConnectionContainer(ConnectionInfo connectionInfo)
    {
        if (connectionInfo.OpenConnections.Count <= 0)
        {
            return null;
        }

        // No session window yet means nothing can be showing this connection.
        // A Tab whose control has already gone, as mid-teardown, is not a match.
        return Runtime.SessionWindow?.Pages.Tabs
            .Where(tab => tab.Controls.Count > 0)
            .Select(tab => tab.Controls[0])
            .OfType<InterfaceControl>()
            .FirstOrDefault(control => control.Info == connectionInfo);
    }

    private static ConnectionTabPage SetConnectionContainer(
        ConnectionInfo connectionInfo,
        ConnectionWindow window,
        bool inBackground)
    {
        // Null only when AddConnectionTab caught and logged an exception. Going on would host the
        // session in an InterfaceControl with no parent; this stops the open there instead.
        return window.AddConnectionTab(connectionInfo, inBackground)
            ?? throw new InvalidOperationException("The connection tab could not be added.");
    }

    private void SetConnectionEventHandlers(ProtocolBase newProtocol)
    {
        newProtocol.Disconnected += Prot_Event_Disconnected;
        newProtocol.Connected += Prot_Event_Connected;
        newProtocol.Closed += Prot_Event_Closed;
        newProtocol.ErrorOccured += Prot_Event_ErrorOccured;
    }

    private static void BuildConnectionInterfaceController(
        ConnectionInfo connectionInfo,
        ProtocolBase newProtocol,
        Control connectionContainer)
    {
        newProtocol.InterfaceControl = new InterfaceControl(connectionContainer, newProtocol, connectionInfo);
    }
    #endregion

    #region Event handlers
    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static void Prot_Event_Disconnected(object sender, string disconnectedMessage)
    {
        try
        {
            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                string.Format(CultureInfo.CurrentCulture, Language.strProtocolEventDisconnected, disconnectedMessage));

            var prot = (ProtocolBase)sender;
            if (prot.AssignedInterfaceControl.Info.Protocol != ProtocolType.RDP)
            {
                return;
            }

            string reasonCode = disconnectedMessage.Split("\r\n".ToCharArray())[0];
            string desc = disconnectedMessage.Replace("\r\n", " ");

            // Only logged, as for a fatal error below: the Session's own Tab shows the reason (ADR-0064).
            if (Convert.ToInt32(reasonCode, CultureInfo.InvariantCulture) > 3)
            {
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg,
                    Language.strRdpDisconnected + Environment.NewLine + desc);
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strProtocolEventDisconnectFailed, ex);
        }
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private void Prot_Event_Closed(object sender)
    {
        try
        {
            var prot = (ProtocolBase)sender;
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.strConnenctionCloseEvent);
            string connDetail = prot.AssignedInterfaceControl.Info.Hostname != ""
                ? prot.AssignedInterfaceControl.Info.Hostname
                : "UNKNOWN";

            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                string.Format(
                    CultureInfo.CurrentCulture,
                    Language.strConnenctionClosedByUser,
                    connDetail,
                    prot.AssignedInterfaceControl.Info.Protocol,
                    Environment.UserName));
            prot.AssignedInterfaceControl.Info.OpenConnections.Remove(prot);
            if (_activeConnections.Contains(prot.AssignedInterfaceControl.Info.ConstantID))
            {
                _activeConnections.Remove(prot.AssignedInterfaceControl.Info.ConstantID);
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strConnenctionCloseEventFailed, ex);
        }
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    private static void Prot_Event_Connected(object sender)
    {
        var prot = (ProtocolBase)sender;
        Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.strConnectionEventConnected);
        Runtime.MessageCollector.AddMessage(
            MessageClass.InformationMsg,
            string.Format(
                CultureInfo.CurrentCulture,
                Language.strConnectionEventConnectedDetail,
                prot.AssignedInterfaceControl.Info.Hostname,
                prot.AssignedInterfaceControl.Info.Protocol,
                Environment.UserName,
                prot.AssignedInterfaceControl.Info.Description,
                prot.AssignedInterfaceControl.Info.UserField));
    }

    [SuppressMessage("Performance", "CA1863",
                     Justification = "The format is a localized resource read at run time; "
                                     + "a cached CompositeFormat would freeze the UI language.")]
    internal static void Prot_Event_ErrorOccured(object sender, string errorMessage)
    {
        try
        {
            Runtime.MessageCollector.AddMessage(
                MessageClass.InformationMsg,
                Language.strConnectionEventErrorOccured);
            var prot = (ProtocolBase)sender;

            if (prot.AssignedInterfaceControl.Info.Protocol != ProtocolType.RDP)
            {
                return;
            }

            if (Convert.ToInt32(errorMessage, CultureInfo.InvariantCulture) > -1)
            {
                Runtime.MessageCollector.AddMessage(
                    MessageClass.WarningMsg,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        Language.strConnectionRdpErrorDetail,
                        errorMessage,
                        RdpProtocol.FatalErrors.GetError(errorMessage)));
            }
        }
        catch (Exception ex)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.strConnectionEventConnectionFailed, ex);
        }
    }
    #endregion
}
