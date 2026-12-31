using System.ComponentModel;

using mRemoteUG.Connection.Protocol;
using mRemoteUG.Tree;


namespace mRemoteUG.Connection;

public class PuttySessionInfo : ConnectionInfo
{
    #region Properties
    [ReadOnly(true)]
    public override string PuttySession { get; set; } = string.Empty;

    [ReadOnly(true)]
    public override string Name { get; set; } = string.Empty;

    [ReadOnly(true), Browsable(false)]
    public override string Description { get; set; } = string.Empty;

    [ReadOnly(true), Browsable(false)]
    public override string Icon
    {
        get { return "PuTTY"; }
        set { }
    }

    [ReadOnly(true)]
    public override string Hostname { get; set; } = string.Empty;

    [ReadOnly(true)]
    public override string Username { get; set; } = string.Empty;

    [ReadOnly(true), Browsable(false)]
    public override string Password { get; set; } = string.Empty;

    [ReadOnly(true)]
    public override ProtocolType Protocol { get; set; }

    [ReadOnly(true)]
    public override int Port { get; set; }

    [ReadOnly(true), Browsable(false)]
    public override string UserField { get; set; } = string.Empty;
    #endregion


    public override TreeNodeType GetTreeNodeType()
    {
        return TreeNodeType.PuttySession;
    }

}
