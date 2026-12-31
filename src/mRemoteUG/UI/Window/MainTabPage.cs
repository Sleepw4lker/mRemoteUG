using System.ComponentModel;

namespace mRemoteUG.UI.Window;

/// <summary>
/// The page of one Tab of the main window: a Session's (<see cref="ConnectionTabPage"/>), or the
/// connections Tab's (<see cref="TreeTabPage"/>).
/// </summary>
/// <remarks>The title bar shortens the title itself, for the width it has.</remarks>
public abstract class MainTabPage : Panel
{
    private string _title = "";

    /// <summary>The Tab has another title.</summary>
    internal event EventHandler? TitleChanged;

    /// <summary>The Tab's full title, as the user sees it: what Rename Tab shows.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title
    {
        get => _title;
        set
        {
            if (_title == value)
            {
                return;
            }

            _title = value;
            TitleChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
