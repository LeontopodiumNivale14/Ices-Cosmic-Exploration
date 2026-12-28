namespace ICE.Ui;

/// <summary>
/// Normal window, just with the ChillCore theme on it (colors, title bar, border). <br></br>
/// The main window doesn't need this, IceTabWindow already does it on its own.
/// </summary>
internal abstract class ThemedWindow(string name) : Window(name)
{
    private IDisposable? chrome;
    private IDisposable? theme;

    // Begin() is what reads the window colors, so this has to happen before it. If you override these, make sure to call base
    public override void PreDraw()
    {
        chrome = Theme_Colors.PushIceWindowChrome();
        theme = Theme_Colors.PushIceTheme();
    }

    public override void PostDraw()
    {
        theme?.Dispose();
        chrome?.Dispose();
        theme = chrome = null;
    }
}
