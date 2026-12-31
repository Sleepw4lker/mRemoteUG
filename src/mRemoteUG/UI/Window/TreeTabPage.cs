using System.ComponentModel;

namespace mRemoteUG.UI.Window;

/// <summary>
/// The connections Tab: the Connection Tree on the left and the config grid on the right (ADR-0067).
/// </summary>
/// <remarks>
/// It is no Session, and a type of its own says so: whatever closes, counts, moves or reconnects
/// Sessions works on <see cref="ConnectionTabPage"/> and never gets to see this one.
/// </remarks>
public sealed class TreeTabPage : MainTabPage
{
    /// <summary>The scale of <see cref="TreeSharePermille"/>.</summary>
    private const int ShareScale = 1000;

    internal const int DefaultTreeSharePermille = 400;
    private const int MinToolWidth = 100;

    private readonly SplitContainer _split;
    private BaseWindow? _tree;
    private BaseWindow? _config;

    public TreeTabPage()
    {
        Title = Language.strConnections;
        // Sized before it gets its minimums: they have to fit the size it is made with. Without a
        // fixed panel, both sides keep their share when the window changes its size.
        _split = new SplitContainer
        {
            Size = new Size(MinToolWidth * 4, MinToolWidth),
            Panel1MinSize = MinToolWidth,
            Panel2MinSize = MinToolWidth,
            Dock = DockStyle.Fill
        };
        Controls.Add(_split);
        TreeSharePermille = DefaultTreeSharePermille;
    }

    /// <summary>
    /// Embeds the two Tool Windows. Call once, when the page is on its window already: the Tool
    /// Windows scale themselves by the font they get from there.
    /// </summary>
    internal void Host(BaseWindow tree, BaseWindow config)
    {
        if (_tree != null)
        {
            throw new InvalidOperationException("The connections Tab has its Tool Windows already.");
        }

        _tree = tree;
        _config = config;
        tree.EmbedIn(_split.Panel1);
        config.EmbedIn(_split.Panel2);
    }

    /// <summary>
    /// How much of the width the tree takes, in thousandths, or 0 while the page is too small to
    /// say. A value that does not fit is brought within the minimum widths.
    /// </summary>
    /// <remarks>A share and not a width, so it holds for every window size and every scaling.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int TreeSharePermille
    {
        get => HasRoom ? (int)Math.Round(_split.SplitterDistance * (double)ShareScale / UsableWidth) : 0;
        set
        {
            if (HasRoom)
            {
                _split.SplitterDistance = Math.Clamp((int)Math.Round(UsableWidth * (double)value / ShareScale),
                                                     _split.Panel1MinSize, UsableWidth - _split.Panel2MinSize);
            }
        }
    }

    private int UsableWidth => _split.Width - _split.SplitterWidth;

    /// <summary>A SplitContainer throws for every position while its two minimums do not fit.</summary>
    private bool HasRoom => UsableWidth > _split.Panel1MinSize + _split.Panel2MinSize;

    internal bool TreeHasFocus => _tree?.ContainsFocus == true;

    internal void FocusTree() => _tree?.FocusContent();

    internal void FocusConfig() => _config?.FocusContent();

    /// <summary>Gives the page the keyboard: the tree, unless something on the page has it already.</summary>
    internal void FocusContent()
    {
        if (Focused || !ContainsFocus)
        {
            FocusTree();
        }
    }
}
