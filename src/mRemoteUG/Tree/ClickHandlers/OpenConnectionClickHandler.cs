using mRemoteUG.Connection;


namespace mRemoteUG.Tree;

public class OpenConnectionClickHandler : ITreeNodeClickHandler<ConnectionInfo>
{
    private readonly IConnectionInitiator _connectionInitiator;
    private readonly ConnectionInfo.Force _force;

    public OpenConnectionClickHandler(
        IConnectionInitiator connectionInitiator,
        ConnectionInfo.Force force = ConnectionInfo.Force.None)
    {
        ArgumentNullException.ThrowIfNull(connectionInitiator);

        _connectionInitiator = connectionInitiator;
        _force = force;
    }

    public void Execute(ConnectionInfo clickedNode)
    {
        ArgumentNullException.ThrowIfNull(clickedNode);

        if (clickedNode.GetTreeNodeType() != TreeNodeType.Connection
            && clickedNode.GetTreeNodeType() != TreeNodeType.PuttySession)
        {
            return;
        }

        _connectionInitiator.OpenConnection(clickedNode, _force);
    }
}
