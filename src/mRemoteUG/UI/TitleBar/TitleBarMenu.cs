namespace mRemoteUG.UI.TitleBar;

/// <summary>The menu strip in the title bar, which leaves the window's top edge to the window.</summary>
internal sealed class TitleBarMenu : MenuStrip
{
    /// <remarks>
    /// The button is as high as the title bar, so without this its upper pixels would open the menu
    /// where the window is resized everywhere else.
    /// </remarks>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == TitleBarNative.WM_NCHITTEST
            && Parent is TitleBarStrip strip
            && strip.HitTest(TitleBarNative.PointFrom(m.LParam)) != TitleBarNative.HTCLIENT)
        {
            m.Result = TitleBarNative.HTTRANSPARENT;
            return;
        }

        base.WndProc(ref m);
    }
}
