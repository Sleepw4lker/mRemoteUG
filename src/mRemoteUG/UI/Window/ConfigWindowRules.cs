using mRemoteUG.Connection;
using mRemoteUG.Connection.Protocol;
using mRemoteUG.Connection.Protocol.RDP;
using mRemoteUG.Container;
using mRemoteUG.Tree.Root;

namespace mRemoteUG.UI.Window;

/// <summary>
/// The decisions <see cref="ConfigWindow"/> makes about what it shows: which properties its grid
/// hides, and which of its toolbar buttons are enabled and checked for the selected object.
/// </summary>
/// <remarks>
/// Moved out of the window unchanged, so they can be tested without a form. The window asks
/// these and applies the answer; it decides nothing itself.
/// </remarks>
internal static class ConfigWindowRules
{
    /// <summary>
    /// The view buttons checked after one of them is checked or unchecked.
    /// </summary>
    /// <remarks>
    /// Checking a view unchecks the other three; unchecking one leaves the others as they are.
    /// </remarks>
    internal static ConfigToolbarButtons SetChecked(
        ConfigToolbarButtons checkedViews,
        ConfigToolbarButtons view,
        bool value)
    {
        return value ? view : checkedViews & ~view;
    }

    /// <summary>
    /// The toolbar state, and what the grid shows, when <paramref name="propertyGridObject"/> is
    /// selected while <paramref name="checkedViews"/> are checked.
    /// </summary>
    /// <exception cref="InvalidCastException">
    /// An inheritance object whose parent is not a connection, selected in the inheritance view.
    /// </exception>
    /// <exception cref="NullReferenceException">
    /// An inheritance object without a parent, selected in the inheritance view.
    /// </exception>
    internal static ConfigToolbarState ToolbarFor(object? propertyGridObject, ConfigToolbarButtons checkedViews)
    {
        if (propertyGridObject is ConnectionInfo connectionInfo)
        {
            if (connectionInfo is ContainerInfo containerInfo)
            {
                if (containerInfo is RootNodeInfo rootNodeInfo)
                {
                    return RootToolbar(rootNodeInfo, checkedViews);
                }

                ConfigToolbarButtons folderEnabled =
                    ConfigToolbarButtons.Properties
                    | ConfigToolbarButtons.Icon
                    | (containerInfo.Parent != null && !(containerInfo.Parent is RootNodeInfo)
                        ? ConfigToolbarButtons.Inheritance
                        : ConfigToolbarButtons.None);

                return new ConfigToolbarState(
                    folderEnabled, ConfigToolbarButtons.Properties, true, containerInfo, containerInfo);
            }

            return ConnectionToolbar(connectionInfo, checkedViews);
        }

        if (propertyGridObject is ConnectionInfoInheritance inheritance)
        {
            return InheritanceToolbar(inheritance, checkedViews);
        }

        return new ConfigToolbarState(ConfigToolbarButtons.None, checkedViews, false, null, null);
    }

    private static ConfigToolbarState RootToolbar(RootNodeInfo rootNodeInfo, ConfigToolbarButtons checkedViews)
    {
        // ReSharper disable once SwitchStatementMissingSomeCases
        switch (rootNodeInfo.Type)
        {
            case RootNodeType.Connection:
                return new ConfigToolbarState(
                    ConfigToolbarButtons.Properties
                    | ConfigToolbarButtons.DefaultProperties
                    | ConfigToolbarButtons.DefaultInheritance,
                    ConfigToolbarButtons.Properties,
                    true,
                    rootNodeInfo,
                    rootNodeInfo);
            case RootNodeType.PuttySessions:
                return new ConfigToolbarState(
                    ConfigToolbarButtons.Properties, ConfigToolbarButtons.Properties, true, rootNodeInfo, rootNodeInfo);
        }

        return new ConfigToolbarState(ConfigToolbarButtons.None, checkedViews, true, rootNodeInfo, rootNodeInfo);
    }

    private static ConfigToolbarState ConnectionToolbar(
        ConnectionInfo connectionInfo,
        ConfigToolbarButtons checkedViews)
    {
        const ConfigToolbarButtons ownViews = ConfigToolbarButtons.Properties
                                              | ConfigToolbarButtons.Inheritance
                                              | ConfigToolbarButtons.Icon
                                              | ConfigToolbarButtons.HostStatus;

        if (checkedViews.HasFlag(ConfigToolbarButtons.Properties))
        {
            ConfigToolbarButtons enabled =
                ConfigToolbarButtons.Properties
                | ConfigToolbarButtons.Icon
                | ConfigToolbarButtons.HostStatus
                | (!(connectionInfo is PuttySessionInfo) &&
                   connectionInfo.Parent != null &&
                   !(connectionInfo.Parent is RootNodeInfo)
                    ? ConfigToolbarButtons.Inheritance
                    : ConfigToolbarButtons.None);

            return new ConfigToolbarState(enabled, checkedViews, true, connectionInfo, connectionInfo);
        }

        if (checkedViews.HasFlag(ConfigToolbarButtons.DefaultProperties))
        {
            if (connectionInfo is DefaultConnectionInfo)
            {
                return new ConfigToolbarState(
                    ConfigToolbarButtons.Properties
                    | ConfigToolbarButtons.DefaultProperties
                    | ConfigToolbarButtons.DefaultInheritance
                    | ConfigToolbarButtons.Icon,
                    checkedViews,
                    true,
                    connectionInfo,
                    connectionInfo);
            }

            return new ConfigToolbarState(
                ownViews, ConfigToolbarButtons.Properties, true, connectionInfo, connectionInfo);
        }

        if (checkedViews.HasFlag(ConfigToolbarButtons.Inheritance))
        {
            return new ConfigToolbarState(ownViews, checkedViews, true, connectionInfo.Inheritance, connectionInfo);
        }

        if (checkedViews.HasFlag(ConfigToolbarButtons.DefaultInheritance))
        {
            return new ConfigToolbarState(
                ownViews, ConfigToolbarButtons.Properties, true, connectionInfo, connectionInfo);
        }

        return new ConfigToolbarState(ConfigToolbarButtons.None, checkedViews, false, null, connectionInfo);
    }

    private static ConfigToolbarState InheritanceToolbar(
        ConnectionInfoInheritance inheritance,
        ConfigToolbarButtons checkedViews)
    {
        if (checkedViews.HasFlag(ConfigToolbarButtons.Inheritance))
        {
            // Only a connection's own inheritance is shown with this view checked, and its parent
            // is that connection. The throw replaces the NRE below, which ConfigWindow also caught.
            ConnectionInfo parent = (ConnectionInfo?)inheritance.Parent
                ?? throw new InvalidOperationException("The inheritance shown belongs to no connection.");
            ConfigToolbarButtons enabled =
                ConfigToolbarButtons.Properties
                | ConfigToolbarButtons.Inheritance
                | ConfigToolbarButtons.Icon
                | (!parent.IsContainer ? ConfigToolbarButtons.HostStatus : ConfigToolbarButtons.None);

            return new ConfigToolbarState(enabled, ConfigToolbarButtons.Inheritance, true, inheritance, parent);
        }

        if (checkedViews.HasFlag(ConfigToolbarButtons.DefaultInheritance))
        {
            return new ConfigToolbarState(
                ConfigToolbarButtons.Properties
                | ConfigToolbarButtons.DefaultProperties
                | ConfigToolbarButtons.DefaultInheritance,
                ConfigToolbarButtons.DefaultInheritance,
                true,
                inheritance,
                null);
        }

        return new ConfigToolbarState(ConfigToolbarButtons.None, checkedViews, true, inheritance, null);
    }

    /// <summary>
    /// The settings that only mean something on RDP, which the root and the other protocols hide.
    /// </summary>
    /// <remarks>
    /// <see cref="AbstractConnectionRecord.SoundQuality"/> stays last: the root spreads all but it, so its
    /// list keeps the order it always had.
    /// </remarks>
    private static readonly string[] s_rdpOnlyProperties =
    [
        nameof(ConnectionInfo.CacheBitmaps),
        nameof(ConnectionInfo.Colors),
        nameof(ConnectionInfo.DisplayThemes),
        nameof(ConnectionInfo.DisplayWallpaper),
        nameof(ConnectionInfo.EnableFontSmoothing),
        nameof(ConnectionInfo.EnableDesktopComposition),
        nameof(ConnectionInfo.Domain),
        nameof(ConnectionInfo.RDGatewayDomain),
        nameof(ConnectionInfo.RDGatewayHostname),
        nameof(ConnectionInfo.RDGatewayPassword),
        nameof(ConnectionInfo.RDGatewayUsageMethod),
        nameof(ConnectionInfo.RDGatewayUseConnectionCredentials),
        nameof(ConnectionInfo.RDGatewayUsername),
        nameof(ConnectionInfo.RDPAuthenticationLevel),
        nameof(ConnectionInfo.RDPMinutesToIdleTimeout),
        nameof(ConnectionInfo.RDPAlertIdleTimeout),
        nameof(ConnectionInfo.LoadBalanceInfo),
        nameof(ConnectionInfo.RedirectDiskDrives),
        nameof(ConnectionInfo.RedirectKeys),
        nameof(ConnectionInfo.RedirectPorts),
        nameof(ConnectionInfo.RedirectPrinters),
        nameof(ConnectionInfo.RedirectSmartCards),
        nameof(ConnectionInfo.RedirectClipboard),
        nameof(ConnectionInfo.RedirectSound),
        nameof(ConnectionInfo.Resolution),
        nameof(ConnectionInfo.AutomaticResize),
        nameof(ConnectionInfo.UseConsoleSession),
        nameof(ConnectionInfo.UseCredSsp),
        nameof(ConnectionInfo.SoundQuality),
    ];

    /// <summary>
    /// The names of the properties the grid hides while it shows <paramref name="selectedObject"/>.
    /// </summary>
    /// <remarks>
    /// A name can appear more than once; the grid hides it either way.
    /// </remarks>
    internal static string[] HiddenProperties(object? selectedObject)
    {
        if (selectedObject is RootNodeInfo rootInfo)
        {
            return RootHiddenProperties(rootInfo);
        }

        if (selectedObject is not ConnectionInfo conI)
        {
            return [];
        }

        // Each protocol shows only the properties that apply to it.
        // RDP keeps its conditional sub-property rules; the PuTTY-driven protocols
        // hide the RDP-specific settings wholesale.
        List<string> strHide = conI.Protocol switch
        {
            ProtocolType.RDP => RdpHiddenProperties(conI),
            ProtocolType.SSH1 or ProtocolType.SSH2 => [.. s_rdpOnlyProperties],
            ProtocolType.Telnet or ProtocolType.Rlogin or ProtocolType.RAW =>
            [
                .. s_rdpOnlyProperties,
                nameof(ConnectionInfo.Username),
                nameof(ConnectionInfo.Password),
            ],
            _ => [],
        };

        if (conI is DefaultConnectionInfo)
        {
            strHide.Add(nameof(ConnectionInfo.Hostname));
            strHide.Add(nameof(ConnectionInfo.Name));
            // Not a default any more (#316): the defaults are stored unencrypted.
            strHide.Add(nameof(ConnectionInfo.Password));
            strHide.Add(nameof(ConnectionInfo.RDGatewayPassword));
        }
        else
        {
            AddInheritedProperties(conI, strHide);
        }

        return strHide.ToArray();
    }

    private static string[] RootHiddenProperties(RootNodeInfo rootInfo)
    {
        // The root's own Password is a bool (whether the file is password protected), not the
        // connection's password, so it is named on RootNodeInfo.
        string[] puttySessionsOnly = rootInfo.Type == RootNodeType.PuttySessions
            ? [nameof(RootNodeInfo.Password)]
            : [];

        return
        [
            .. puttySessionsOnly,
            .. s_rdpOnlyProperties[..^1],
            nameof(ConnectionInfo.Icon),
            nameof(ConnectionInfo.Hostname),
            nameof(ConnectionInfo.Username),
            nameof(ConnectionInfo.Protocol),
            nameof(ConnectionInfo.Port),
            nameof(ConnectionInfo.PuttySession),
            nameof(ConnectionInfo.UserField),
            nameof(ConnectionInfo.Description),
            nameof(ConnectionInfo.SoundQuality),
        ];
    }

    private static List<string> RdpHiddenProperties(ConnectionInfo conI)
    {
        List<string> strHide = [nameof(ConnectionInfo.PuttySession)];
        if (conI.RDPMinutesToIdleTimeout <= 0)
        {
            strHide.Add(nameof(ConnectionInfo.RDPAlertIdleTimeout));
        }

        if (conI.RDGatewayUsageMethod == RdpProtocol.RDGatewayUsageMethod.Never)
        {
            strHide.Add(nameof(ConnectionInfo.RDGatewayDomain));
            strHide.Add(nameof(ConnectionInfo.RDGatewayHostname));
            strHide.Add(nameof(ConnectionInfo.RDGatewayPassword));
            strHide.Add(nameof(ConnectionInfo.RDGatewayUseConnectionCredentials));
            strHide.Add(nameof(ConnectionInfo.RDGatewayUsername));
        }
        else if (conI.RDGatewayUseConnectionCredentials == RdpProtocol.RDGatewayUseConnectionCredentials.Yes)
        {
            strHide.Add(nameof(ConnectionInfo.RDGatewayDomain));
            strHide.Add(nameof(ConnectionInfo.RDGatewayPassword));
            strHide.Add(nameof(ConnectionInfo.RDGatewayUsername));
        }

        if (!(conI.Resolution == RdpProtocol.RDPResolutions.FitToWindow
              || conI.Resolution == RdpProtocol.RDPResolutions.Fullscreen))
        {
            strHide.Add(nameof(ConnectionInfo.AutomaticResize));
        }

        if (conI.RedirectSound != RdpProtocol.RDPSounds.BringToThisComputer)
        {
            strHide.Add(nameof(ConnectionInfo.SoundQuality));
        }

        return strHide;
    }

    /// <summary>
    /// Hides each property <paramref name="conI"/> inherits from its folder.
    /// </summary>
    /// <remarks>
    /// The flag is read from <see cref="ConnectionInfoInheritance"/>, but the name hidden is the
    /// property of the <see cref="ConnectionInfo"/> the grid shows, so a rename on either side
    /// breaks the build rather than the grid.
    /// </remarks>
    private static void AddInheritedProperties(ConnectionInfo conI, List<string> strHide)
    {
        ConnectionInfoInheritance inheritance = conI.Inheritance;
        AddIf(inheritance.CacheBitmaps, nameof(ConnectionInfo.CacheBitmaps));
        AddIf(inheritance.Colors, nameof(ConnectionInfo.Colors));
        AddIf(inheritance.Description, nameof(ConnectionInfo.Description));
        AddIf(inheritance.DisplayThemes, nameof(ConnectionInfo.DisplayThemes));
        AddIf(inheritance.DisplayWallpaper, nameof(ConnectionInfo.DisplayWallpaper));
        AddIf(inheritance.EnableFontSmoothing, nameof(ConnectionInfo.EnableFontSmoothing));
        AddIf(inheritance.EnableDesktopComposition, nameof(ConnectionInfo.EnableDesktopComposition));
        AddIf(inheritance.Domain, nameof(ConnectionInfo.Domain));
        AddIf(inheritance.Icon, nameof(ConnectionInfo.Icon));
        AddIf(inheritance.Password, nameof(ConnectionInfo.Password));
        AddIf(inheritance.Port, nameof(ConnectionInfo.Port));
        AddIf(inheritance.PuttySession, nameof(ConnectionInfo.PuttySession));
        AddIf(inheritance.Protocol, nameof(ConnectionInfo.Protocol));
        AddIf(inheritance.RedirectDiskDrives, nameof(ConnectionInfo.RedirectDiskDrives));
        AddIf(inheritance.RedirectKeys, nameof(ConnectionInfo.RedirectKeys));
        AddIf(inheritance.RedirectPorts, nameof(ConnectionInfo.RedirectPorts));
        AddIf(inheritance.RedirectPrinters, nameof(ConnectionInfo.RedirectPrinters));
        AddIf(inheritance.RedirectSmartCards, nameof(ConnectionInfo.RedirectSmartCards));
        AddIf(inheritance.RedirectClipboard, nameof(ConnectionInfo.RedirectClipboard));
        AddIf(inheritance.RedirectSound, nameof(ConnectionInfo.RedirectSound));
        AddIf(inheritance.Resolution, nameof(ConnectionInfo.Resolution));
        AddIf(inheritance.AutomaticResize, nameof(ConnectionInfo.AutomaticResize));
        AddIf(inheritance.UseConsoleSession, nameof(ConnectionInfo.UseConsoleSession));
        AddIf(inheritance.UseCredSsp, nameof(ConnectionInfo.UseCredSsp));
        AddIf(inheritance.RDPAuthenticationLevel, nameof(ConnectionInfo.RDPAuthenticationLevel));
        AddIf(inheritance.RDPMinutesToIdleTimeout, nameof(ConnectionInfo.RDPMinutesToIdleTimeout));
        AddIf(inheritance.RDPAlertIdleTimeout, nameof(ConnectionInfo.RDPAlertIdleTimeout));
        AddIf(inheritance.LoadBalanceInfo, nameof(ConnectionInfo.LoadBalanceInfo));
        AddIf(inheritance.Username, nameof(ConnectionInfo.Username));
        AddIf(conI.IsContainer, nameof(ConnectionInfo.Hostname));
        AddIf(inheritance.UserField, nameof(ConnectionInfo.UserField));
        AddIf(inheritance.RDGatewayUsageMethod, nameof(ConnectionInfo.RDGatewayUsageMethod));
        AddIf(inheritance.RDGatewayHostname, nameof(ConnectionInfo.RDGatewayHostname));
        AddIf(inheritance.RDGatewayUsername, nameof(ConnectionInfo.RDGatewayUsername));
        AddIf(inheritance.RDGatewayPassword, nameof(ConnectionInfo.RDGatewayPassword));
        AddIf(inheritance.RDGatewayDomain, nameof(ConnectionInfo.RDGatewayDomain));
        AddIf(inheritance.RDGatewayUseConnectionCredentials, nameof(ConnectionInfo.RDGatewayUseConnectionCredentials));
        // Named a second time, as it always was; the grid hides it either way.
        AddIf(inheritance.RDGatewayHostname, nameof(ConnectionInfo.RDGatewayHostname));
        AddIf(inheritance.SoundQuality, nameof(ConnectionInfo.SoundQuality));

        void AddIf(bool inherited, string propertyName)
        {
            if (inherited)
            {
                strHide.Add(propertyName);
            }
        }
    }
}
