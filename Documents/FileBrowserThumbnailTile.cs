using Desktop.WinForms;

namespace KatjeCompiler.Documents;

internal sealed class BrowserThumbnailTile : Panel
{
    private readonly PictureBox _picture = new() { SizeMode = PictureBoxSizeMode.Normal, BackColor = SystemColors.Window };
    private readonly CheckBox _check = new() { AutoSize = true };
    private readonly Label _name = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private Point _dragOrigin;
    private bool _dragStarted;

    internal BrowserThumbnailTile(BrowserFileEntry entry)
    {
        Entry = entry;
        BorderStyle = BorderStyle.FixedSingle;
        BackColor = SystemColors.Control;
        Margin = new Padding(6);
        if (entry.Category == BrowserFileCategory.Images)
        {
            Size = new Size(180, 350);
            _picture.SetBounds(6, 6, 166, 300);
            _name.SetBounds(34, 310, 134, 34);
            _check.SetBounds(6, 310, 22, 24);
        }
        else
        {
            Size = new Size(190, 92);
            _picture.SetBounds(8, 8, 48, 48);
            _name.SetBounds(64, 8, 116, 56);
            _check.SetBounds(8, 62, 22, 24);
        }
        _name.Text = entry.Name;
        _name.AccessibleDescription = entry.Path;
        _check.AccessibleName = $"Select {entry.Name}";
        Controls.AddRange([_picture, _name, _check]);
        UpdateSelectionColor();
        HookMouseEvents(this);
    }

    internal BrowserFileEntry Entry { get; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsChecked { get => _check.Checked; set => _check.Checked = value; }
    internal bool IsSelected { get; private set; }
    internal event EventHandler? Selected;
    internal event EventHandler? Activated;
    internal event EventHandler? ContextRequested;
    internal event EventHandler? DragRequested;

    internal void SetThumbnail(Image image)
    {
        Image? previous = _picture.Image;
        _picture.Image = image;
        int width = image.Width;
        Size = new Size(Math.Max(180, width + 14), 350);
        _picture.SetBounds((ClientSize.Width - width) / 2, 6, width, image.Height);
        _name.SetBounds(34, 310, ClientSize.Width - 42, 34);
        _check.SetBounds(6, 310, 22, 24);
        previous?.Dispose();
    }

    internal void SetIcon(Image image)
    {
        _picture.SizeMode = PictureBoxSizeMode.CenterImage;
        _picture.Image = image;
    }

    internal void SetThumbnailError(string message)
    {
        AccessibleDescription = $"{Entry.Path} — {message}";
        _name.Text = $"{Entry.Name} (preview unavailable)";
        _picture.BackColor = SystemColors.ControlLight;
    }

    internal void SetSelected(bool selected)
    {
        IsSelected = selected;
        UpdateSelectionColor();
    }

    internal static Bitmap CreateThumbnail(string path, int height)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        int width = Math.Max(1, (int)Math.Round(source.Width * (double)height / source.Height));
        var thumbnail = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        try
        {
            using Graphics graphics = Graphics.FromImage(thumbnail);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.DrawImage(source, new Rectangle(0, 0, width, height));
            return thumbnail;
        }
        catch
        {
            thumbnail.Dispose();
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Image? image = _picture.Image;
            _picture.Image = null;
            image?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void HookMouseEvents(Control control)
    {
        if (!ReferenceEquals(control, _check))
        {
            control.MouseDown += (_, e) =>
            {
                _dragOrigin = control.PointToScreen(e.Location);
                _dragStarted = false;
                if (e.Button == MouseButtons.Left)
                {
                    Selected?.Invoke(this, EventArgs.Empty);
                    SetSelected(true);
                }
            };
            control.MouseMove += (_, e) =>
            {
                if (_dragStarted || e.Button != MouseButtons.Left) return;
                Point current = control.PointToScreen(e.Location);
                Rectangle dragBounds = new(_dragOrigin, Size.Empty);
                dragBounds.Inflate(SystemInformation.DragSize);
                if (dragBounds.Contains(current)) return;
                _dragStarted = true;
                DragRequested?.Invoke(this, EventArgs.Empty);
            };
            control.MouseDoubleClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) Activated?.Invoke(this, EventArgs.Empty);
            };
            control.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(this, EventArgs.Empty);
            };
        }
        foreach (Control child in control.Controls) HookMouseEvents(child);
    }

    private void UpdateSelectionColor() => BackColor = IsSelected ? SystemColors.Highlight : SystemColors.Control;
}
