using System.ComponentModel;
// ReSharper disable UnusedAutoPropertyAccessor.Global


namespace mRemoteUG.UI.Window;

public class BaseWindow : Form
{
    /// <summary>
    /// Deliberately does not set <see cref="ContainerControl.AutoScaleMode"/>.
    /// </summary>
    /// <remarks>
    /// Every derived window sets its own mode and baseline in its own InitializeComponent,
    /// because they do not share a font: four of them set Segoe UI 8.25pt (baseline 6x13)
    /// and the rest keep the ambient Segoe UI 9pt (baseline 7x15).
    /// <para>
    /// Setting the mode here instead looks tidier and is wrong. Assigning AutoScaleMode
    /// computes and caches CurrentAutoScaleDimensions, and a base constructor runs before
    /// the derived InitializeComponent has set the font - so the cache holds the ambient
    /// font's metric, the derived font never replaces it, and the window is scaled by a
    /// factor measured against a font it does not use. Measured, not theorised: it made the
    /// four 8.25pt windows 5% too tall, scaling their height by 20/13 rather than 19/13.
    /// </para>
    /// </remarks>
    public BaseWindow()
    {
    }

    #region Public Properties

    /// <summary>
    /// When true, a user-initiated close hides the window instead of disposing it.
    /// The singleton tool windows rely on this: they live as long as the main window.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HideOnClose { get; set; }

    #endregion

    /// <summary>Makes this window a child of <paramref name="host"/> that fills it, and shows it.</summary>
    internal void EmbedIn(Control host)
    {
        TopLevel = false;
        FormBorderStyle = FormBorderStyle.None;
        Dock = DockStyle.Fill;
        host.Controls.Add(this);
        Show();
    }

    /// <summary>Puts the keyboard where this window wants it, whatever had it last.</summary>
    internal virtual void FocusContent() => Focus();

    #region Private Methods
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (HideOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }
    #endregion
}
