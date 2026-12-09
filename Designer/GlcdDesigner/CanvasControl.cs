using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Glcd.Core;

namespace GlcdDesigner;

public enum Tool { Select, Text, Line, Rect, Circle, Bitmap, Value, Bar, Gauge, Chart, Menu, String }

/// <summary>Lienzo de 128x64 ampliado, con selección, arrastre y creación de elementos.</summary>
public sealed class CanvasControl : Control
{
    private const int Pad = 12;
    public static readonly Color LcdBack = Color.FromArgb(29, 52, 201);
    public static readonly Color LcdPixel = Color.FromArgb(233, 240, 255);

    private readonly MonoCanvas _canvas = new();
    private readonly Bitmap _bmp = new(MonoCanvas.Width, MonoCanvas.Height, PixelFormat.Format32bppArgb);
    private int _zoom = 6;
    private bool _grid = true;

    private GlcdElement? _drag;
    private Point _dragStart;
    private bool _dragChanged;
    private GlcdElement? _creating;
    private Point _createStart;

    public GlcdScreen? Screen { get; set; }
    public SimState? Sim { get; set; }
    public GlcdElement? Selected { get; set; }
    public Tool Tool { get; set; } = Tool.Select;
    public bool Simulate { get; set; }

    /// <summary>Antes de modificar el proyecto (para deshacer).</summary>
    public event Action? BeforeChange;
    /// <summary>Después de mover, crear o borrar.</summary>
    public event Action? Changed;
    public event Action<GlcdElement?>? SelectionChanged;
    public event Action<GlcdElement>? ElementCreated;
    public event Action<Point>? CursorPixel;
    public event Action<GuiKey>? SimKey;
    /// <summary>Clic con la herramienta Imagen (el formulario abre el importador).</summary>
    public event Action<Point>? BitmapRequested;

    public CanvasControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        BackColor = Color.FromArgb(32, 36, 40);
        UpdateSize();
    }

    public int Zoom
    {
        get => _zoom;
        set { _zoom = Math.Clamp(value, 2, 12); UpdateSize(); Invalidate(); }
    }

    public bool ShowGrid { get => _grid; set { _grid = value; Invalidate(); } }

    /// <summary>Último render (para copiar o comparar).</summary>
    public MonoCanvas Canvas => _canvas;

    private void UpdateSize() => Size = new Size(MonoCanvas.Width * _zoom + 2 * Pad, MonoCanvas.Height * _zoom + 2 * Pad);

    private Point ToPixel(Point p) => new(
        Math.Clamp((p.X - Pad) / _zoom, 0, MonoCanvas.Width - 1),
        Math.Clamp((p.Y - Pad) / _zoom, 0, MonoCanvas.Height - 1));

    private Rectangle ToScreen(IntRect r) => new(Pad + r.X * _zoom, Pad + r.Y * _zoom, r.W * _zoom, r.H * _zoom);

    // ------------------------------------------------------------------ dibujo

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var scr = Simulate ? Sim?.Screen : Screen;
        if (scr is null || Sim is null) return;

        ScreenRenderer.Render(_canvas, scr, Sim);
        BlitCanvas();

        var dest = new Rectangle(Pad, Pad, MonoCanvas.Width * _zoom, MonoCanvas.Height * _zoom);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_bmp, dest);
        g.PixelOffsetMode = PixelOffsetMode.Default;

        if (_grid && _zoom >= 4)
        {
            using var pen = new Pen(Color.FromArgb(40, 255, 255, 255));
            for (int x = 0; x <= MonoCanvas.Width; x++)
                g.DrawLine(pen, dest.X + x * _zoom, dest.Y, dest.X + x * _zoom, dest.Bottom);
            for (int y = 0; y <= MonoCanvas.Height; y++)
                g.DrawLine(pen, dest.X, dest.Y + y * _zoom, dest.Right, dest.Y + y * _zoom);
            using var pen8 = new Pen(Color.FromArgb(70, 255, 255, 255));
            for (int x = 0; x <= MonoCanvas.Width; x += 8)
                g.DrawLine(pen8, dest.X + x * _zoom, dest.Y, dest.X + x * _zoom, dest.Bottom);
            for (int y = 0; y <= MonoCanvas.Height; y += 8)
                g.DrawLine(pen8, dest.X, dest.Y + y * _zoom, dest.Right, dest.Y + y * _zoom);
        }

        using (var border = new Pen(Color.FromArgb(150, 160, 170), 2))
            g.DrawRectangle(border, dest.X - 1, dest.Y - 1, dest.Width + 1, dest.Height + 1);

        if (!Simulate && Selected is not null && scr.Elements.Contains(Selected))
        {
            var r = ToScreen(Selected.Bounds);
            r.Inflate(2, 2);
            using var sel = new Pen(Color.Gold, 2) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(sel, r);
        }

        if (Simulate)
        {
            using var f = new Font("Segoe UI", 9f, FontStyle.Bold);
            TextRenderer.DrawText(g, "SIMULACIÓN  (↑ ↓  Enter  Esc)", f, new Point(Pad, 0), Color.Gold);
        }
    }

    private void BlitCanvas()
    {
        var data = _bmp.LockBits(new Rectangle(0, 0, MonoCanvas.Width, MonoCanvas.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var px = new int[MonoCanvas.Width * MonoCanvas.Height];
        int on = LcdPixel.ToArgb(), off = LcdBack.ToArgb();
        for (int y = 0; y < MonoCanvas.Height; y++)
            for (int x = 0; x < MonoCanvas.Width; x++)
                px[y * MonoCanvas.Width + x] = _canvas.Get(x, y) ? on : off;
        for (int y = 0; y < MonoCanvas.Height; y++)
            Marshal.Copy(px, y * MonoCanvas.Width, data.Scan0 + y * data.Stride, MonoCanvas.Width);
        _bmp.UnlockBits(data);
    }

    // ------------------------------------------------------------------ ratón

    private GlcdElement? HitTest(Point p)
    {
        if (Screen is null) return null;
        for (int i = Screen.Elements.Count - 1; i >= 0; i--)
        {
            var b = Screen.Elements[i].Bounds;
            var grow = new IntRect(b.X - 1, b.Y - 1, b.W + 2, b.H + 2);
            if (grow.Contains(p.X, p.Y)) return Screen.Elements[i];
        }
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (Simulate || Screen is null || e.Button != MouseButtons.Left) return;
        var p = ToPixel(e.Location);

        if (Tool == Tool.Select)
        {
            Selected = HitTest(p);
            SelectionChanged?.Invoke(Selected);
            _drag = Selected;
            _dragStart = p;
            _dragChanged = false;
            Invalidate();
            return;
        }

        if (Tool == Tool.Bitmap) { BitmapRequested?.Invoke(p); return; }

        BeforeChange?.Invoke();
        var el = Create(Tool, p);
        Screen.Elements.Add(el);
        _creating = el;
        _createStart = p;
        Selected = el;
        SelectionChanged?.Invoke(el);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToPixel(e.Location);
        CursorPixel?.Invoke(p);
        if (Simulate) return;

        if (_drag is not null && e.Button == MouseButtons.Left)
        {
            int dx = p.X - _dragStart.X, dy = p.Y - _dragStart.Y;
            if (dx == 0 && dy == 0) return;
            if (!_dragChanged) { BeforeChange?.Invoke(); _dragChanged = true; }
            _drag.Move(dx, dy);
            _dragStart = p;
            Invalidate();
        }
        else if (_creating is not null && e.Button == MouseButtons.Left)
        {
            ShapeFromDrag(_creating, _createStart, p);
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag is not null && _dragChanged) Changed?.Invoke();
        _drag = null;
        if (_creating is not null)
        {
            var el = _creating;
            _creating = null;
            ElementCreated?.Invoke(el);
            Changed?.Invoke();
        }
    }

    private static void ShapeFromDrag(GlcdElement el, Point a, Point b)
    {
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        int w = Math.Abs(b.X - a.X) + 1, h = Math.Abs(b.Y - a.Y) + 1;
        switch (el)
        {
            case LineElement l: l.X2 = b.X; l.Y2 = b.Y; break;
            case CircleElement c: c.R = Math.Max(1, (int)Math.Round(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)))); break;
            case GaugeElement g: g.R = Math.Max(6, Math.Abs(b.X - a.X)); break;
            case RectElement r: r.X = x; r.Y = y; r.W = w; r.H = h; break;
            case BarElement r: r.X = x; r.Y = y; r.W = w; r.H = h; r.Vertical = h > w; break;
            case ChartElement r: r.X = x; r.Y = y; r.W = w; r.H = h; break;
            case MenuElement m: m.X = x; m.Y = y; m.W = w; m.VisibleRows = Math.Max(1, h / MenuElement.RowHeight); break;
        }
    }

    public static GlcdElement Create(Tool tool, Point p)
    {
        GlcdElement el = tool switch
        {
            Tool.Text => new TextElement { Text = "Texto" },
            Tool.Line => new LineElement(),
            Tool.Rect => new RectElement(),
            Tool.Circle => new CircleElement(),
            Tool.Value => new ValueElement(),
            Tool.Bar => new BarElement(),
            Tool.Gauge => new GaugeElement(),
            Tool.Chart => new ChartElement(),
            Tool.Menu => new MenuElement(),
            Tool.String => new StringElement(),
            _ => new TextElement(),
        };
        el.X = p.X; el.Y = p.Y;
        if (el is LineElement l) { l.X2 = Math.Min(127, p.X + 30); l.Y2 = p.Y; }
        return el;
    }

    // ------------------------------------------------------------------ teclado

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Enter or Keys.Escape
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Simulate)
        {
            GuiKey k = e.KeyCode switch
            {
                Keys.Up => GuiKey.Up,
                Keys.Down => GuiKey.Down,
                Keys.Enter or Keys.Right => GuiKey.Ok,
                Keys.Escape or Keys.Back or Keys.Left => GuiKey.Back,
                _ => GuiKey.None,
            };
            if (k != GuiKey.None) { SimKey?.Invoke(k); e.Handled = true; }
            return;
        }

        if (Selected is null) return;
        int step = e.Control ? 8 : 1;
        int dx = e.KeyCode == Keys.Left ? -step : e.KeyCode == Keys.Right ? step : 0;
        int dy = e.KeyCode == Keys.Up ? -step : e.KeyCode == Keys.Down ? step : 0;
        if (dx == 0 && dy == 0) return;
        BeforeChange?.Invoke();
        if (e.Shift) Selected.Resize(dx, dy); else Selected.Move(dx, dy);
        e.Handled = true;
        Invalidate();
        Changed?.Invoke();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bmp.Dispose();
        base.Dispose(disposing);
    }
}
