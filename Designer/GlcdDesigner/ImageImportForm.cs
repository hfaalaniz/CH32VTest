using System.Drawing.Drawing2D;

namespace GlcdDesigner;

/// <summary>Convierte una imagen (PNG, BMP, JPG) en un mapa de bits monocromo para el GLCD.</summary>
public sealed class ImageImportForm : Form
{
    private readonly Image _src;
    private readonly NumericUpDown _w = new() { Minimum = 1, Maximum = 128, Width = 60 };
    private readonly NumericUpDown _h = new() { Minimum = 1, Maximum = 64, Width = 60 };
    private readonly CheckBox _keep = new() { Text = "Mantener proporción", Checked = true, AutoSize = true };
    private readonly TrackBar _thr = new() { Minimum = 0, Maximum = 255, Value = 128, TickFrequency = 32, Width = 220 };
    private readonly CheckBox _dither = new() { Text = "Tramado (Floyd-Steinberg)", AutoSize = true };
    private readonly CheckBox _invert = new() { Text = "Invertir", AutoSize = true };
    private readonly PictureBox _preview = new() { BackColor = CanvasControl.LcdBack, Size = new Size(128 * 3, 64 * 3) };
    private bool _busy;

    public int ResultWidth { get; private set; }
    public int ResultHeight { get; private set; }
    public byte[] ResultData { get; private set; } = [];

    public ImageImportForm(Image src)
    {
        _src = src;
        Text = "Importar imagen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        double k = Math.Min(1.0, Math.Min(128.0 / src.Width, 64.0 / src.Height));
        _w.Value = Math.Max(1, (int)Math.Round(src.Width * k));
        _h.Value = Math.Max(1, (int)Math.Round(src.Height * k));

        var ok = new Button { Text = "Aceptar", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        AcceptButton = ok; CancelButton = cancel;

        var size = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        size.Controls.AddRange([new Label { Text = "Ancho", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _w,
                                new Label { Text = "Alto", AutoSize = true, Margin = new Padding(12, 6, 4, 0) }, _h, _keep]);
        var thr = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        thr.Controls.AddRange([new Label { Text = "Umbral", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _thr, _dither, _invert]);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([cancel, ok]);

        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        root.Controls.Add(size); root.Controls.Add(thr); root.Controls.Add(_preview); root.Controls.Add(buttons);
        Controls.Add(root);

        _w.ValueChanged += (_, _) => { if (_keep.Checked && !_busy) Sync(true); Convert(); };
        _h.ValueChanged += (_, _) => { if (_keep.Checked && !_busy) Sync(false); Convert(); };
        _thr.ValueChanged += (_, _) => Convert();
        _dither.CheckedChanged += (_, _) => Convert();
        _invert.CheckedChanged += (_, _) => Convert();
        Convert();
    }

    private void Sync(bool fromWidth)
    {
        _busy = true;
        double ratio = (double)_src.Height / _src.Width;
        if (fromWidth) _h.Value = Math.Clamp((int)Math.Round((double)_w.Value * ratio), 1, 64);
        else _w.Value = Math.Clamp((int)Math.Round((double)_h.Value / ratio), 1, 128);
        _busy = false;
    }

    private void Convert()
    {
        int w = (int)_w.Value, h = (int)_h.Value;
        using var scaled = new Bitmap(w, h);
        using (var g = Graphics.FromImage(scaled))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_src, 0, 0, w, h);
        }

        var lum = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = scaled.GetPixel(x, y);
                float a = c.A / 255f;
                lum[y * w + x] = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) * a + 255f * (1 - a);
            }

        int bpr = (w + 7) / 8;
        var data = new byte[bpr * h];
        float t = _thr.Value;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = lum[y * w + x];
                bool on = v < t;                       // oscuro = píxel encendido
                if (_dither.Checked)
                {
                    float err = v - (on ? 0 : 255);
                    if (x + 1 < w) lum[y * w + x + 1] += err * 7 / 16;
                    if (y + 1 < h)
                    {
                        if (x > 0) lum[(y + 1) * w + x - 1] += err * 3 / 16;
                        lum[(y + 1) * w + x] += err * 5 / 16;
                        if (x + 1 < w) lum[(y + 1) * w + x + 1] += err * 1 / 16;
                    }
                }
                if (_invert.Checked) on = !on;
                if (on) data[y * bpr + x / 8] |= (byte)(0x80 >> (x & 7));
            }

        ResultWidth = w; ResultHeight = h; ResultData = data;

        var prev = new Bitmap(128 * 3, 64 * 3);
        using (var g = Graphics.FromImage(prev))
        {
            g.Clear(CanvasControl.LcdBack);
            using var b = new SolidBrush(CanvasControl.LcdPixel);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if ((data[y * bpr + x / 8] & (0x80 >> (x & 7))) != 0) g.FillRectangle(b, x * 3, y * 3, 3, 3);
        }
        var old = _preview.Image;
        _preview.Image = prev;
        old?.Dispose();
    }
}
