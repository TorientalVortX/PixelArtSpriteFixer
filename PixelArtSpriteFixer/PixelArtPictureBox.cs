using System.Drawing;
using System.Drawing.Drawing2D;

namespace PixelArtSpriteFixer;

public class PixelArtPictureBox : Control
{
    private Bitmap? _image;
    private float _zoom = 1.0f;
    private PointF _offset = PointF.Empty;
    private Point _lastMouse;
    private bool _dragging;
    private bool _checkerboard = true;

    public Bitmap? Image
    {
        get => _image;
        set { _image = value; FitToView(); Invalidate(); }
    }

    public bool ShowCheckerboard
    {
        get => _checkerboard;
        set { _checkerboard = value; Invalidate(); }
    }

    public PixelArtPictureBox()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.FromArgb(30, 30, 30);
    }

    public void FitToView()
    {
        if (_image == null || Width == 0 || Height == 0) return;
        float zx = (float)Width / _image.Width;
        float zy = (float)Height / _image.Height;
        _zoom = Math.Min(zx, zy) * 0.9f;
        _zoom = Math.Max(_zoom, 0.1f);
        _offset = new PointF(
            (Width - _image.Width * _zoom) / 2f,
            (Height - _image.Height * _zoom) / 2f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        FitToView();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        float oldZoom = _zoom;
        float factor = e.Delta > 0 ? 1.15f : 1f / 1.15f;
        _zoom = Math.Clamp(_zoom * factor, 0.1f, 100f);

        float mx = e.X - _offset.X;
        float my = e.Y - _offset.Y;
        _offset = new PointF(
            e.X - mx * (_zoom / oldZoom),
            e.Y - my * (_zoom / oldZoom));

        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Middle)
        {
            _dragging = true;
            _lastMouse = e.Location;
            Cursor = Cursors.SizeAll;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            _offset = new PointF(
                _offset.X + (e.X - _lastMouse.X),
                _offset.Y + (e.Y - _lastMouse.Y));
            _lastMouse = e.Location;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Cursor = Cursors.Default;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;

        if (_image == null)
        {
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("No image loaded.\nDrag & drop or click \"Load Image\".",
                Font, Brushes.Gray, ClientRectangle, sf);
            return;
        }

        if (_checkerboard)
        {
            float imgX = _offset.X, imgY = _offset.Y;
            float imgW = _image.Width * _zoom, imgH = _image.Height * _zoom;
            DrawCheckerboard(g, imgX, imgY, imgW, imgH);
        }

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_image, _offset.X, _offset.Y, _image.Width * _zoom, _image.Height * _zoom);

        string info = $"{_image.Width}Ãƒâ€”{_image.Height}  Zoom: {_zoom:P0}";
        using var bgBrush = new SolidBrush(Color.FromArgb(160, 0, 0, 0));
        var textSize = g.MeasureString(info, Font);
        g.FillRectangle(bgBrush, 4, Height - textSize.Height - 6, textSize.Width + 4, textSize.Height + 2);
        g.DrawString(info, Font, Brushes.White, 6, Height - textSize.Height - 5);
    }

    private static void DrawCheckerboard(Graphics g, float x, float y, float w, float h)
    {
        const int cellSize = 8;
        var light = Color.FromArgb(200, 200, 200);
        var dark = Color.FromArgb(150, 150, 150);
        using var lightBrush = new SolidBrush(light);
        using var darkBrush = new SolidBrush(dark);

        g.SetClip(new RectangleF(x, y, w, h));
        int cols = (int)Math.Ceiling(w / cellSize) + 1;
        int rows = (int)Math.Ceiling(h / cellSize) + 1;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                var brush = (r + c) % 2 == 0 ? lightBrush : darkBrush;
                g.FillRectangle(brush, x + c * cellSize, y + r * cellSize, cellSize, cellSize);
            }
        }
        g.ResetClip();
    }
}
