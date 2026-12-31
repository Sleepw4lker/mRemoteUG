using System.ComponentModel;

using mRemoteUG.Tools;

namespace mRemoteUG.Tree.Root;

public class RootPuttySessionsNodeInfo : RootNodeInfo
{
    private string _name;
    private readonly bool _constructed;


    public RootPuttySessionsNodeInfo() : base(RootNodeType.PuttySessions)
    {
        _name = Language.strPuttySavedSessionsRootName;
        base.IsExpanded = Settings.Default.PuttySavedSessionsExpanded;
        _constructed = true;
    }

    #region Public Properties
    /// <summary>
    /// Kept in the user settings, not the connections file: this node is rebuilt from the
    /// PuTTY registry on every start and is never serialized, so without this it would
    /// always come up collapsed.
    /// </summary>
    [Browsable(false)]
    public override bool IsExpanded
    {
        get => base.IsExpanded;
        set
        {
            base.IsExpanded = value;

            // ContainerInfo's constructor sets IsExpanded = true and reaches this override
            // before ours has run; storing that would overwrite what the user left.
            if (_constructed)
            {
                Settings.Default.PuttySavedSessionsExpanded = value;
            }
        }
    }

    [LocalizedAttributes.LocalizedDefaultValue("strPuttySavedSessionsRootName")]
    public override string Name
    {
        get { return _name; }
        set
        {
            _name = value;
        }
    }

    public override TreeNodeType GetTreeNodeType()
    {
        return TreeNodeType.PuttyRoot;
    }
    #endregion
}
