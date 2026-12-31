using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace mRemoteUG.Tools;

/// <summary>
/// What the Tab of a dropped RDP Session shows: why it ended, whether the server answers, and
/// "Reconnect when ready" (ADR-0064).
/// </summary>
/// <remarks>
/// It keeps itself in the middle of its parent, whatever size either of them takes. A dropped
/// Session may sit in an inactive Tab while the window is resized or moved to another monitor.
/// </remarks>
public partial class ReconnectGroup
{
    // In lines of text rather than pixels, so the width follows the font and with it the DPI.
    private const int ReasonWidthInLines = 24;

    private Control? _host;
    private bool _fitting;

    public ReconnectGroup()
    {
        InitializeComponent();
        ApplyLanguage();
    }

    /// <summary>Why the Session ended, in words.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Reason
    {
        get => lblReason.Text;
        set
        {
            lblReason.Text = value;
            FitIntoTheHost();
        }
    }

    private bool _offersReconnect = true;

    /// <summary>
    /// Whether the Session can be opened again on the same control. False after a fatal error: the
    /// group then says how to get a new one instead of offering the tick box.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool OffersReconnect
    {
        get => _offersReconnect;
        set
        {
            _offersReconnect = value;
            pnlServerStatus.Visible = value;
            chkReconnectWhenReady.Visible = value;
            lblHint.Visible = !value;
            tmrAnimation.Enabled = value;
            FitIntoTheHost();
        }
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        WatchTheHost(Parent);
        FitIntoTheHost();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitIntoTheHost();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        FitIntoTheHost();
    }

    private void WatchTheHost(Control? host)
    {
        if (_host is not null)
        {
            _host.ClientSizeChanged -= OnHostSizeChanged;
        }

        _host = host;
        if (_host is not null)
        {
            _host.ClientSizeChanged += OnHostSizeChanged;
        }
    }

    private void OnHostSizeChanged(object? sender, EventArgs e) => FitIntoTheHost();

    /// <summary>
    /// Wraps the texts to the room there is and puts the group in the middle of it. A reason too
    /// tall for the Tab is cut short with an ellipsis, so the tick box and Close stay in reach.
    /// </summary>
    private void FitIntoTheHost()
    {
        // The setters below change this control's size, which comes back here.
        if (_fitting || _host is null || Disposing || IsDisposed)
        {
            return;
        }

        _fitting = true;
        try
        {
            // Fixed at its longest text, or the group would change size with every tick.
            lblAnimation.Size = TextRenderer.MeasureText("»»»", Font);

            Size room = _host.ClientSize;
            int chrome = PreferredSize.Width - pnlContent.PreferredSize.Width + lblReason.Margin.Horizontal
                         + pnlContent.Padding.Horizontal;
            int width = Math.Max(1, Math.Min(Font.Height * ReasonWidthInLines, room.Width - chrome));
            lblHint.MaximumSize = new Size(width, 0);
            lblReason.MaximumSize = new Size(width, 0);

            int overflow = PreferredSize.Height - room.Height;
            if (overflow > 0)
            {
                lblReason.MaximumSize =
                    new Size(width, Math.Max(Font.Height, lblReason.PreferredHeight - overflow));
            }

            Size = PreferredSize;
            Location = new Point(Math.Max(0, (room.Width - Width) / 2), Math.Max(0, (room.Height - Height) / 2));
        }
        finally
        {
            _fitting = false;
        }
    }

    private bool _serverReady;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ServerReady
    {
        get
        {
            return _serverReady;
        }
        set
        {
            SetStatusImage(value ? Resources.HostStatus_On : Resources.HostStatus_Off);

            _serverReady = value;
        }
    }

    private delegate void SetStatusImageCB(Image img);
    private void SetStatusImage(Image img)
    {
        if (pbServerStatus.InvokeRequired)
        {
            var d = new SetStatusImageCB(SetStatusImage);
            ParentForm?.Invoke(d, new object[] { img });
        }
        else
        {
            pbServerStatus.Image = img;
        }
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in ReconnectGroup.Designer.cs.")]
    private void chkReconnectWhenReady_CheckedChanged(object? sender, EventArgs e)
    {
        _reconnectWhenReady = chkReconnectWhenReady.Checked;
        ReconnectWhenReadyChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Reconnect when ready" was ticked or unticked.</summary>
    public event EventHandler? ReconnectWhenReadyChanged;

    private bool _reconnectWhenReady;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReconnectWhenReady
    {
        get
        {
            return _reconnectWhenReady;
        }
        set
        {
            _reconnectWhenReady = value;
            SetCheckbox(value);
        }
    }

    private delegate void SetCheckboxCB(bool val);
    private void SetCheckbox(bool val)
    {
        if (chkReconnectWhenReady.InvokeRequired)
        {
            var d = new SetCheckboxCB(SetCheckbox);
            ParentForm?.Invoke(d, new object[] { val });
        }
        else
        {
            chkReconnectWhenReady.Checked = val;
        }
    }

    public delegate void CloseClickedHandler();
    private CloseClickedHandler? _closeClickedEvent;

    public event CloseClickedHandler CloseClicked
    {
        add
        {
            _closeClickedEvent = (CloseClickedHandler?)Delegate.Combine(_closeClickedEvent, value);
        }
        remove
        {
            _closeClickedEvent = (CloseClickedHandler?)Delegate.Remove(_closeClickedEvent, value);
        }
    }


    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in ReconnectGroup.Designer.cs.")]
    private void btnClose_Click(object? sender, EventArgs e)
    {
        _closeClickedEvent?.Invoke();
    }

    [SuppressMessage("Style", "IDE1006", Justification = "The name is wired in ReconnectGroup.Designer.cs.")]
    private void tmrAnimation_Tick(object? sender, EventArgs e)
    {
        switch (lblAnimation.Text)
        {
            case "":
                lblAnimation.Text = "»";
                break;
            case "»":
                lblAnimation.Text = "»»";
                break;
            case "»»":
                lblAnimation.Text = "»»»";
                break;
            case "»»»":
                lblAnimation.Text = "";
                break;
        }
    }

    private delegate void DisposeReconnectGroupCB();
    public void DisposeReconnectGroup()
    {
        if (InvokeRequired)
        {
            var d = new DisposeReconnectGroupCB(DisposeReconnectGroup);
            ParentForm?.Invoke(d);
        }
        else
        {
            Dispose();
        }
    }

    private void ApplyLanguage()
    {
        grpDisconnected.Text = Language.strGroupboxDisconnected;
        lblHint.Text = Language.strRdpFatalErrorHint;
        btnClose.Text = Language.strButtonClose;
        lblServerStatus.Text = Language.strLabelServerStatus;
        chkReconnectWhenReady.Text = Language.strCheckboxReconnectWhenReady;
    }
}
