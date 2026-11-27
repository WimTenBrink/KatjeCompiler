using KatjeCompiler.UI;

namespace KatjeCompiler.Documents;

internal sealed class ImageThumbnailToolTip : Form
{
    private readonly Bitmap _thumbnail;
    private readonly PictureBox _pictureBox;
    private readonly System.Windows.Forms.Timer _autoCloseTimer = new() { Interval = 15_000 };

    public ImageThumbnailToolTip(Bitmap thumbnail, Point location)
    {
        _thumbnail = thumbnail ?? throw new ArgumentNullException(nameof(thumbnail));
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.White;
        ClientSize = thumbnail.Size;
        Location = FitToWorkingArea(location, thumbnail.Size);
        _pictureBox = new PictureBox
        {
            Dock = DockStyle.Fill,
            Image = thumbnail,
            SizeMode = PictureBoxSizeMode.Normal,
            BackColor = Color.White
        };
        Controls.Add(_pictureBox);
        _autoCloseTimer.Tick += (_, _) => Close();
        Shown += (_, _) => _autoCloseTimer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _autoCloseTimer.Stop();
            _autoCloseTimer.Dispose();
            _pictureBox.Image = null;
            _thumbnail.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Point FitToWorkingArea(Point location, Size size)
    {
        Rectangle workingArea = Screen.FromPoint(location).WorkingArea;
        int x = Math.Clamp(location.X, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - size.Width));
        int y = Math.Clamp(location.Y, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - size.Height));
        return new Point(x, y);
    }
}
