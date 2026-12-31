using System.ComponentModel;

namespace mRemoteUG.UI.Window;

/// <summary>The Tab of one Session: the page the Session sits in, and the icon the title bar shows.</summary>
public class ConnectionTabPage : MainTabPage
{
    /// <summary>The name of the connection's icon; the title bar fetches it at the size it draws.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? IconName { get; init; }
}
