using System.ComponentModel;

using mRemoteUG.Connection;
using mRemoteUG.Container;
using mRemoteUG.Tools;


namespace mRemoteUG.Tree.Root;

[DefaultProperty("Name")]
public class RootNodeInfo : ContainerInfo
{
    private string _name;
    private string _customPassword = "";
    private bool _passwordProtected;

    public RootNodeInfo(RootNodeType rootType, string uniqueId)
        : base(uniqueId)
    {
        _name = Language.strConnections;
        Type = rootType;
    }

    public RootNodeInfo(RootNodeType rootType)
        : this(rootType, Guid.NewGuid().ToString())
    {
    }

    #region Public Properties

    [LocalizedAttributes.LocalizedCategory("strCategoryDisplay"),
     Browsable(true),
     LocalizedAttributes.LocalizedDefaultValue("strConnections"),
     LocalizedAttributes.LocalizedDisplayName("strPropertyNameName"),
     LocalizedAttributes.LocalizedDescription("strPropertyDescriptionName")]
    public override string Name
    {
        get { return _name; }
        set { SetField(ref _name, value ?? string.Empty, nameof(Name)); }
    }

    /// <summary>
    /// Whether the connections file has a password. Set from the grid, it asks for the password
    /// and saves at once (ConfigWindow.ApplyRootPasswordChange); a security setting, so not under
    /// Display with the name (#466). Ordered after Display, so the name stays first.
    /// </summary>
    [LocalizedAttributes.LocalizedCategory("strCategorySecurity", 2),
        Browsable(true),
        LocalizedAttributes.LocalizedDisplayName("strPasswordProtect"),
        LocalizedAttributes.LocalizedDescription("strPropertyDescriptionPasswordProtect"),
        TypeConverter(typeof(MiscTools.YesNoTypeConverter))]
    public new bool Password
    {
        get { return _passwordProtected; }
        set { SetField(ref _passwordProtected, value, nameof(Password)); }
    }

    [Browsable(false)]
    public string PasswordString
    {
        get
        {
            return Password ? _customPassword : DefaultPassword;
        }
        set
        {
            _customPassword = value;
            Password = !string.IsNullOrEmpty(value) && _customPassword != DefaultPassword;
        }
    }

    [Browsable(false)]
    public string DefaultPassword { get; } = "mR3m";

    [Browsable(false)]
    public RootNodeType Type { get; set; }

    public override TreeNodeType GetTreeNodeType()
    {
        return Type == RootNodeType.Connection
            ? TreeNodeType.Root
            : TreeNodeType.PuttyRoot;
    }
    #endregion

    public override void AddChildAt(ConnectionInfo newChildItem, int index)
    {
        newChildItem.Inheritance.DisableInheritance();
        base.AddChildAt(newChildItem, index);
    }

    public override void RemoveChild(ConnectionInfo removalTarget)
    {
        removalTarget.Inheritance.EnableInheritance();
        base.RemoveChild(removalTarget);
    }
}
