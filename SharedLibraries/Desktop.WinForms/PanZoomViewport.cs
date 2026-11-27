namespace Desktop.WinForms;

public sealed class PanZoomViewport : IDisposable
{
    private Control? _control;
    private Action? _refresh;
    private Point _dragStart;
    private PointF _panStart;
    private bool _dragging;
    private bool _disposed;

    public float Zoom { get; private set; } = 1f;
    public PointF Pan { get; private set; }

    public void Attach(Control control, Action refresh)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(refresh);
        Detach();
        _control = control;
        _refresh = refresh;
        control.MouseEnter += FocusViewport;
        control.MouseWheel += ZoomViewport;
        control.MouseDown += BeginPan;
        control.MouseMove += PanViewport;
        control.MouseUp += EndPan;
        control.MouseDoubleClick += ResetViewport;
        control.Disposed += ControlDisposed;
    }

    public RectangleF Transform(RectangleF bounds)
    {
        PointF center = new(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
        return new RectangleF(center.X + Pan.X - bounds.Width * Zoom / 2f,
            center.Y + Pan.Y - bounds.Height * Zoom / 2f, bounds.Width * Zoom, bounds.Height * Zoom);
    }

    public PointF Transform(PointF point, RectangleF bounds)
    {
        PointF center = new(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
        return new PointF(center.X + Pan.X + (point.X - center.X) * Zoom,
            center.Y + Pan.Y + (point.Y - center.Y) * Zoom);
    }

    public void ZoomAt(float factor, Point anchor, Rectangle bounds, float minimumZoom = .1f, float maximumZoom = 20f)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        PointF center = new(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f);
        float worldX = (anchor.X - center.X - Pan.X) / Zoom;
        float worldY = (anchor.Y - center.Y - Pan.Y) / Zoom;
        Zoom = Math.Clamp(Zoom * factor, minimumZoom, maximumZoom);
        Pan = new PointF(anchor.X - center.X - worldX * Zoom, anchor.Y - center.Y - worldY * Zoom);
        _refresh?.Invoke();
    }

    public void PanBy(float deltaX, float deltaY)
    {
        Pan = new PointF(Pan.X + deltaX, Pan.Y + deltaY);
        _refresh?.Invoke();
    }

    public void Reset()
    {
        Zoom = 1;
        Pan = PointF.Empty;
        _refresh?.Invoke();
    }

    private void FocusViewport(object? sender, EventArgs e) => _control?.Focus();

    private void ZoomViewport(object? sender, MouseEventArgs e)
    {
        if (_control is null) return;
        ZoomAt(e.Delta > 0 ? 1.15f : 1f / 1.15f, e.Location, _control.ClientRectangle);
    }

    private void BeginPan(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragStart = e.Location;
        _panStart = Pan;
        if (_control is not null)
        {
            _control.Capture = true;
            _control.Cursor = Cursors.Hand;
        }
    }

    private void PanViewport(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        Pan = new PointF(_panStart.X + e.X - _dragStart.X, _panStart.Y + e.Y - _dragStart.Y);
        _refresh?.Invoke();
    }

    private void EndPan(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = false;
        if (_control is not null)
        {
            _control.Capture = false;
            _control.Cursor = Cursors.Default;
        }
    }

    private void ResetViewport(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Reset();
    }

    private void ControlDisposed(object? sender, EventArgs e) => Detach();

    private void Detach()
    {
        if (_control is not { } control) return;
        control.MouseEnter -= FocusViewport;
        control.MouseWheel -= ZoomViewport;
        control.MouseDown -= BeginPan;
        control.MouseMove -= PanViewport;
        control.MouseUp -= EndPan;
        control.MouseDoubleClick -= ResetViewport;
        control.Disposed -= ControlDisposed;
        _control = null;
        _refresh = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Detach();
    }
}
