namespace Desktop.WinForms;

public abstract class MediaDocumentForm : SharedFileDocumentForm
{
    private const string WindowsMediaPlayerClassId = "6BF52A52-394A-11D3-B153-00C04F79FAA6";
    private readonly WindowsMediaPlayerControl _player = new() { Dock = DockStyle.Fill, BackColor = Color.Black };
    private readonly Panel _playerPage;
    private readonly bool _isVideo;

    protected MediaDocumentForm(string path, Action<Exception, string> exceptionReporter, bool isVideo) : base(path, exceptionReporter, isVideo ? "Video" : "Audio")
    {
        _isVideo = isVideo;
        var tabs = CreateTabs();
        var page = new TabPage(isVideo ? "Video player" : "Audio player");
        _playerPage = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
        _playerPage.Controls.Add(_player);
        page.Controls.Add(_playerPage);
        tabs.TabPages.Add(page);
        AddPropertiesTab(tabs);
        Controls.Add(tabs);
        Load += (_, _) => LoadMedia();
        FormClosed += (_, _) => _player.Dispose();
    }

    private void LoadMedia()
    {
        try
        {
            if (!File.Exists(FilePath)) throw new FileNotFoundException("The media file was not found.", FilePath);
            dynamic player = _player.GetPlayer();
            player.uiMode = "full";
            player.stretchToFit = _isVideo;
            player.enableContextMenu = false;
            player.settings.autoStart = false;
            player.URL = FilePath;
        }
        catch (Exception exception)
        {
            string action = _isVideo ? "Open video" : "Open audio";
            ShowLoadFailure(exception);
            HandleFailure(exception, action);
        }
    }

    private void ShowLoadFailure(Exception exception)
    {
        _player.Visible = false;
        _playerPage.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Padding = new Padding(24),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = $"The media player could not open this file.{Environment.NewLine}{Environment.NewLine}{exception.Message}{Environment.NewLine}{Environment.NewLine}Check that Windows Media Player and a codec for this file type are available."
        });
    }

    private sealed class WindowsMediaPlayerControl : AxHost
    {
        public WindowsMediaPlayerControl() : base(WindowsMediaPlayerClassId) { }

        public object GetPlayer() => GetOcx() ?? throw new InvalidOperationException("Windows Media Player did not initialize its ActiveX object.");
    }
}
