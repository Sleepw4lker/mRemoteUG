namespace mRemoteUG.UI.Forms.OptionsPages;

public sealed partial class TabsPage
{
    public TabsPage()
    {
        InitializeComponent();
    }

    public override string PageName
    {
        get => Language.strTabs;
        set { }
    }

    public override void ApplyLanguage()
    {
        base.ApplyLanguage();

        chkOpenNewTabRightOfSelected.Text = Language.strOpenNewTabRight;
        chkShowLogonInfoOnTabs.Text = Language.strShowLogonInfoOnTabs;
        chkShowProtocolOnTabs.Text = Language.strShowProtocolOnTabs;
        chkDoubleClickClosesTab.Text = Language.strDoubleClickTabClosesIt;
    }

    public override void LoadSettings()
    {
        base.LoadSettings();

        chkOpenNewTabRightOfSelected.Checked = Settings.Default.OpenTabsRightOfSelected;
        chkShowLogonInfoOnTabs.Checked = Settings.Default.ShowLogonInfoOnTabs;
        chkShowProtocolOnTabs.Checked = Settings.Default.ShowProtocolOnTabs;
        chkDoubleClickClosesTab.Checked = Settings.Default.DoubleClickOnTabClosesIt;
    }

    public override void SaveSettings()
    {
        base.SaveSettings();

        Settings.Default.OpenTabsRightOfSelected = chkOpenNewTabRightOfSelected.Checked;
        Settings.Default.ShowLogonInfoOnTabs = chkShowLogonInfoOnTabs.Checked;
        Settings.Default.ShowProtocolOnTabs = chkShowProtocolOnTabs.Checked;
        Settings.Default.DoubleClickOnTabClosesIt = chkDoubleClickClosesTab.Checked;
    }
}
