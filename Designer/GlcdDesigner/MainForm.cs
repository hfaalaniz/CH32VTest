using System.ComponentModel;
using System.Drawing.Imaging;
using Glcd.Core;

namespace GlcdDesigner;

public sealed class MainForm : Form
{
    // ----------------------------------------------------------------- estado
    private GlcdProject _project = null!;
    private string? _path;
    private bool _dirty;
    private SimState _sim = null!;
    private int _screen;
    private GlcdElement? _selected;
    private string _baseline = "";
    private readonly Stack<string> _undo = new(), _redo = new();
    private DeviceClient? _dev;
    private string _exportDir = "";
    private double _animT;
    private int _animTick;
    private bool _sending;
    private bool _suppress;
    private string[] _screenNames = [];

    // ----------------------------------------------------------------- controles
    private readonly CanvasControl _canvas = new() { Location = new Point(8, 8) };
    private readonly ListBox _screens = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly ListBox _elements = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly PropertyGrid _props = new() { Dock = DockStyle.Fill, ToolbarVisible = false, PropertySort = PropertySort.Categorized };
    private readonly DataGridView _vars = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.CellSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None,
    };
    private readonly TextBox _log = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f), BackColor = Color.FromArgb(20, 24, 22), ForeColor = Color.FromArgb(200, 220, 210),
    };
    private readonly Dictionary<Tool, ToolStripButton> _toolButtons = [];
    private readonly ToolStripComboBox _zoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 60 };
    private readonly ToolStripButton _gridBtn = new("Cuadrícula") { CheckOnClick = true, Checked = true };
    private readonly ToolStripButton _simBtn = new("Simular") { CheckOnClick = true };
    private readonly ToolStripButton _animBtn = new("Animar valores") { CheckOnClick = true };
    private readonly ToolStripComboBox _ports = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly ToolStripButton _connectBtn = new("Conectar");
    private readonly ToolStripButton _autoBtn = new("Vista previa automática") { CheckOnClick = true, ToolTipText = "Reenvía el proyecto al dispositivo después de cada cambio." };
    private readonly ToolStripButton _liveValsBtn = new("Enviar valores") { CheckOnClick = true, Checked = true, ToolTipText = "Envía al dispositivo los valores que cambian en la tabla de simulación." };
    private readonly List<ToolStripItem> _deviceItems = [];
    private readonly ToolStripStatusLabel _cursor = new("X: –  Y: –") { AutoSize = false, Width = 110 };
    private readonly ToolStripStatusLabel _packInfo = new("") { AutoSize = false, Width = 260 };
    private readonly ToolStripStatusLabel _devStatus = new("Desconectado") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Visible = false, Width = 160 };
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 120 };
    private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 700 };

    private GlcdScreen CurrentScreen => _project.Screens[_screen];

    public MainForm(string? path)
    {
        Text = "GLCD Designer";
        Size = new Size(1400, 860);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        BuildUi();

        if (path is not null && File.Exists(path)) LoadProject(path);
        else NewProject();
    }

    // ================================================================= interfaz

    private void BuildUi()
    {
        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("&Archivo");
        file.DropDownItems.AddRange([
            Item("&Nuevo", Keys.Control | Keys.N, (_, _) => { if (ConfirmDiscard()) NewProject(); }),
            Item("&Abrir...", Keys.Control | Keys.O, (_, _) => OpenProject()),
            Item("&Guardar", Keys.Control | Keys.S, (_, _) => Save(false)),
            Item("Guardar &como...", Keys.Control | Keys.Shift | Keys.S, (_, _) => Save(true)),
            new ToolStripSeparator(),
            Item("Exportar &código C (gui_pack.c / .h)...", Keys.Control | Keys.E, (_, _) => ExportC()),
            Item("Exportar &paquete binario (.gpk)...", Keys.None, (_, _) => ExportGpk()),
            Item("Exportar pantalla como &PNG...", Keys.None, (_, _) => ExportPng()),
            new ToolStripSeparator(),
            Item("&Salir", Keys.None, (_, _) => Close()),
        ]);
        var edit = new ToolStripMenuItem("&Editar");
        edit.DropDownItems.AddRange([
            Item("&Deshacer", Keys.Control | Keys.Z, (_, _) => Undo()),
            Item("&Rehacer", Keys.Control | Keys.Y, (_, _) => Redo()),
            new ToolStripSeparator(),
            Item("D&uplicar elemento", Keys.None, (_, _) => DuplicateElement(), "Ctrl+D"),
            Item("&Eliminar elemento", Keys.None, (_, _) => DeleteElement(), "Supr"),
            Item("Traer al &frente", Keys.None, (_, _) => Reorder(int.MaxValue)),
            Item("Enviar al f&ondo", Keys.None, (_, _) => Reorder(int.MinValue)),
            new ToolStripSeparator(),
            Item("&Insertar imagen...", Keys.None, (_, _) => InsertBitmap(new Point(0, 0))),
            Item("Reemplazar imagen &seleccionada...", Keys.None, (_, _) => ReplaceBitmap()),
        ]);
        var screen = new ToolStripMenuItem("&Pantalla");
        screen.DropDownItems.AddRange([
            Item("&Nueva pantalla", Keys.None, (_, _) => AddScreen(null)),
            Item("&Duplicar pantalla", Keys.None, (_, _) => AddScreen(CurrentScreen)),
            Item("&Eliminar pantalla", Keys.None, (_, _) => DeleteScreen()),
            new ToolStripSeparator(),
            Item("Mover a&rriba", Keys.None, (_, _) => MoveScreen(-1)),
            Item("Mover a&bajo", Keys.None, (_, _) => MoveScreen(1)),
        ]);
        var device = new ToolStripMenuItem("&Dispositivo");
        device.DropDownItems.AddRange([
            Item("&Enviar proyecto (vista en vivo)", Keys.F5, async (_, _) => await SendLive()),
            Item("&Mostrar pantalla actual", Keys.F6, async (_, _) => await DeviceCall(d => d.ShowAsync(_screen))),
            Item("&Grabar en flash W25Q32", Keys.F7, async (_, _) => await SaveToFlash()),
            Item("&Cargar desde flash", Keys.None, async (_, _) => await DeviceCall(d => d.LoadFlashAsync(), "Proyecto cargado desde la flash.")),
            Item("Enviar &todos los valores de prueba", Keys.None, async (_, _) => await SendAllValues()),
            Item("&Ping", Keys.None, async (_, _) => await Ping()),
        ]);
        var help = new ToolStripMenuItem("A&yuda");
        help.DropDownItems.Add(Item("&Atajos de teclado", Keys.F1, (_, _) => ShowHelp()));
        menu.Items.AddRange([file, edit, screen, device, help]);

        // --- herramientas
        var tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, ImageScalingSize = new Size(16, 16) };
        foreach (var (tool, label, tip) in new (Tool, string, string)[]
        {
            (Tool.Select, "Seleccionar", "Seleccionar y mover (flechas mueven, Shift+flechas cambian tamaño)"),
            (Tool.Text, "Texto", "Texto fijo, fuente 5x7 escalable"),
            (Tool.Line, "Línea", "Arrastrar para dibujar"),
            (Tool.Rect, "Rect", "Rectángulo (arrastrar)"),
            (Tool.Circle, "Círculo", "Círculo (arrastrar el radio)"),
            (Tool.Bitmap, "Imagen", "Importar PNG/BMP/JPG"),
            (Tool.Value, "Valor", "Número de una variable del firmware"),
            (Tool.Bar, "Barra", "Barra de progreso de una variable"),
            (Tool.Gauge, "Medidor", "Aguja semicircular"),
            (Tool.Chart, "Gráfico", "Historial de una variable"),
            (Tool.Menu, "Menú", "Lista navegable que cambia de pantalla"),
            (Tool.String, "Cadena", "Texto que cambia el firmware"),
        })
        {
            var b = new ToolStripButton(label) { ToolTipText = tip, Tag = tool };
            b.Click += (_, _) => SetTool(tool);
            _toolButtons[tool] = b;
            tools.Items.Add(b);
            if (tool == Tool.Select || tool == Tool.Bitmap) tools.Items.Add(new ToolStripSeparator());
        }
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(new ToolStripLabel("Zoom"));
        foreach (int z in new[] { 3, 4, 5, 6, 7, 8, 10, 12 }) _zoom.Items.Add($"{z}x");
        _zoom.SelectedItem = "6x";
        _zoom.SelectedIndexChanged += (_, _) => _canvas.Zoom = int.Parse(_zoom.SelectedItem!.ToString()!.TrimEnd('x'));
        tools.Items.AddRange([_zoom, _gridBtn, new ToolStripSeparator(), _simBtn, _animBtn]);
        _gridBtn.CheckedChanged += (_, _) => _canvas.ShowGrid = _gridBtn.Checked;
        _simBtn.CheckedChanged += (_, _) => SetSimulate(_simBtn.Checked);
        _animBtn.CheckedChanged += (_, _) => _animTimer.Enabled = _animBtn.Checked;

        // --- dispositivo
        var dev = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        var refresh = new ToolStripButton("↻") { ToolTipText = "Actualizar puertos" };
        refresh.Click += (_, _) => RefreshPorts();
        _connectBtn.Click += async (_, _) => await ToggleConnect();
        var send = new ToolStripButton("Enviar en vivo (F5)") { ToolTipText = "Envía todas las pantallas a la RAM del CH32V307" };
        send.Click += async (_, _) => await SendLive();
        var flash = new ToolStripButton("Grabar flash (F7)") { ToolTipText = "Envía el proyecto y lo graba en la W25Q32" };
        flash.Click += async (_, _) => await SaveToFlash();
        var show = new ToolStripButton("Mostrar pantalla (F6)");
        show.Click += async (_, _) => await DeviceCall(d => d.ShowAsync(_screen));
        var up = KeyButton("▲", GuiKey.Up); var down = KeyButton("▼", GuiKey.Down);
        var ok = KeyButton("OK", GuiKey.Ok); var back = KeyButton("◀ Atrás", GuiKey.Back);
        dev.Items.AddRange([new ToolStripLabel("Puerto"), _ports, refresh, _connectBtn, new ToolStripSeparator(),
                            send, flash, show, _autoBtn, _liveValsBtn, new ToolStripSeparator(),
                            new ToolStripLabel("Teclas:"), up, down, ok, back]);
        _deviceItems.AddRange([send, flash, show, up, down, ok, back]);

        var status = new StatusStrip();
        status.Items.AddRange([_cursor, _packInfo, _progress, _devStatus]);

        // --- paneles
        var left = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        left.Panel1.Controls.Add(_screens);
        left.Panel1.Controls.Add(Caption("Pantallas", [
            Mini("+", "Nueva pantalla", () => AddScreen(null)),
            Mini("⧉", "Duplicar pantalla", () => AddScreen(CurrentScreen)),
            Mini("↑", "Subir", () => MoveScreen(-1)),
            Mini("↓", "Bajar", () => MoveScreen(1)),
            Mini("✕", "Eliminar pantalla", DeleteScreen)]));
        left.Panel2.Controls.Add(_elements);
        left.Panel2.Controls.Add(Caption("Elementos (capas)", [
            Mini("⧉", "Duplicar (Ctrl+D)", DuplicateElement),
            Mini("↑", "Hacia adelante", () => Reorder(1)),
            Mini("↓", "Hacia atrás", () => Reorder(-1)),
            Mini("✕", "Eliminar (Supr)", DeleteElement)]));

        var canvasHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(32, 36, 40) };
        canvasHost.Controls.Add(_canvas);
        var center = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        center.Panel1.Controls.Add(canvasHost);
        center.Panel2.Controls.Add(_log);
        center.Panel2.Controls.Add(Caption("Consola del dispositivo", [Mini("⌫", "Limpiar", () => _log.Clear())]));

        var right = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        right.Panel1.Controls.Add(_props);
        right.Panel1.Controls.Add(Caption("Propiedades", []));
        right.Panel2.Controls.Add(_vars);
        right.Panel2.Controls.Add(Caption("Valores de prueba", []));

        var mid = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
        mid.Panel1.Controls.Add(center);
        mid.Panel2.Controls.Add(right);
        var main = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        main.Panel1.Controls.Add(left);
        main.Panel2.Controls.Add(mid);

        Controls.Add(main);
        Controls.Add(dev);
        Controls.Add(tools);
        Controls.Add(menu);
        Controls.Add(status);
        MainMenuStrip = menu;

        Load += (_, _) =>
        {
            main.SplitterDistance = 220;
            mid.SplitterDistance = Math.Max(300, mid.Width - 340);
            center.SplitterDistance = Math.Max(200, center.Height - 150);
            right.SplitterDistance = Math.Max(200, right.Height - 230);
            left.SplitterDistance = Math.Max(120, left.Height / 3);
            RefreshPorts();
            SetTool(Tool.Select);
            UpdateDeviceUi();
        };

        _vars.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "Variable", ReadOnly = true, FillWeight = 45 });
        _vars.Columns.Add(new DataGridViewTextBoxColumn { Name = "kind", HeaderText = "Tipo", ReadOnly = true, FillWeight = 20 });
        _vars.Columns.Add(new DataGridViewTextBoxColumn { Name = "value", HeaderText = "Valor", FillWeight = 35 });
        _vars.CellValueChanged += OnVarEdited;

        _screens.SelectedIndexChanged += (_, _) =>
        {
            if (_suppress) return;
            if (_screens.SelectedIndex >= 0 && _screens.SelectedIndex != _screen) SelectScreen(_screens.SelectedIndex);
        };
        _elements.SelectedIndexChanged += (_, _) =>
        {
            if (_suppress) return;
            var el = _elements.SelectedItem as GlcdElement;
            if (el != _selected) SelectElement(el, fromList: true);
        };
        _props.PropertyValueChanged += OnPropertyChanged;

        _canvas.SelectionChanged += el => SelectElement(el);
        _canvas.Changed += CommitChange;
        _canvas.ElementCreated += _ => SetTool(Tool.Select);
        _canvas.CursorPixel += p => _cursor.Text = $"X: {p.X}  Y: {p.Y}";
        _canvas.SimKey += k => { _sim.Key(k); _canvas.Invalidate(); UpdateSimStatus(); };
        _canvas.BitmapRequested += InsertBitmap;

        _animTimer.Tick += (_, _) => Animate();
        _liveTimer.Tick += async (_, _) => { _liveTimer.Stop(); if (_dev is not null && !_sending) await SendLive(quiet: true); };
    }

    private static ToolStripMenuItem Item(string text, Keys keys, EventHandler click, string? display = null)
    {
        var i = new ToolStripMenuItem(text, null, click);
        if (keys != Keys.None) i.ShortcutKeys = keys;
        if (display is not null) i.ShortcutKeyDisplayString = display;
        return i;
    }

    private ToolStripButton KeyButton(string text, GuiKey key)
    {
        var b = new ToolStripButton(text) { ToolTipText = $"Envía la tecla {key} al dispositivo" };
        b.Click += async (_, _) => await DeviceCall(d => d.KeyAsync(key));
        return b;
    }

    private static Button Mini(string text, string tip, Action click)
    {
        var b = new Button { Text = text, Width = 26, Height = 22, FlatStyle = FlatStyle.Flat, Margin = new Padding(1), TabStop = false };
        b.FlatAppearance.BorderSize = 0;
        new ToolTip().SetToolTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private static Control Caption(string title, Button[] buttons)
    {
        var p = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 26, Padding = new Padding(4, 2, 0, 0), BackColor = SystemColors.ControlLight, WrapContents = false };
        p.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold), Margin = new Padding(0, 4, 8, 0) });
        p.Controls.AddRange(buttons);
        return p;
    }

    // ================================================================= proyecto

    private void NewProject()
    {
        var p = new GlcdProject { Name = "Nuevo proyecto" };
        p.Screens.Add(new GlcdScreen
        {
            Name = "Inicio",
            Elements = [new TextElement { X = 4, Y = 4, Text = "Hola CH32V307", Name = "titulo" }]
        });
        SetProject(p, null);
    }

    private void LoadProject(string path)
    {
        try { SetProject(ProjectIO.Load(path), path); }
        catch (Exception ex) { Error($"No se pudo abrir el proyecto:\n{ex.Message}"); NewProject(); }
    }

    private void SetProject(GlcdProject p, string? path)
    {
        if (p.Screens.Count == 0) p.Screens.Add(new GlcdScreen { Name = "Inicio" });
        _project = p;
        GlcdProject.Current = p;
        _path = path;
        _sim = new SimState(p);
        _sim.ScreenChanged += _ => { UpdateSimStatus(); _canvas.Invalidate(); };
        _sim.MenuSelected += (s, i) => _devStatus.Text = $"GUI_OnSelect(pantalla {s}, ítem {i})";
        _canvas.Sim = _sim;
        _screen = 0;
        _selected = null;
        _undo.Clear(); _redo.Clear();
        _baseline = ProjectIO.ToJson(p);
        _dirty = false;
        RefreshAll();
    }

    private void OpenProject()
    {
        if (!ConfirmDiscard()) return;
        using var dlg = new OpenFileDialog { Filter = "Proyecto GLCD (*.glcd)|*.glcd|Todos (*.*)|*.*" };
        if (dlg.ShowDialog(this) == DialogResult.OK) LoadProject(dlg.FileName);
    }

    private bool Save(bool saveAs)
    {
        if (saveAs || _path is null)
        {
            using var dlg = new SaveFileDialog { Filter = "Proyecto GLCD (*.glcd)|*.glcd", FileName = _path is null ? _project.Name : Path.GetFileName(_path) };
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            _path = dlg.FileName;
        }
        try
        {
            ProjectIO.Save(_project, _path);
            _dirty = false;
            UpdateTitle();
            return true;
        }
        catch (Exception ex) { Error($"No se pudo guardar:\n{ex.Message}"); return false; }
    }

    private bool ConfirmDiscard()
    {
        if (!_dirty) return true;
        var r = MessageBox.Show(this, "¿Guardar los cambios del proyecto?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return r == DialogResult.No || (r == DialogResult.Yes && Save(false));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!ConfirmDiscard()) { e.Cancel = true; return; }
        _dev?.Dispose();
        base.OnFormClosing(e);
    }

    // ================================================================= deshacer

    /// <summary>Registra el estado actual como un paso de deshacer.</summary>
    private void CommitChange()
    {
        string now = ProjectIO.ToJson(_project);
        if (now == _baseline) { RefreshLight(); return; }
        _undo.Push(_baseline);
        _redo.Clear();
        _baseline = now;
        _dirty = true;
        RefreshLight();
        if (_autoBtn.Checked && _dev is not null) { _liveTimer.Stop(); _liveTimer.Start(); }
    }

    private void Undo()
    {
        if (_undo.Count == 0 || (_props.ContainsFocus && IsEditingText())) return;
        _redo.Push(_baseline);
        Restore(_undo.Pop());
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(_baseline);
        Restore(_redo.Pop());
    }

    private void Restore(string json)
    {
        int screen = _screen;
        var p = ProjectIO.FromJson(json);
        _project.Screens = p.Screens;
        _project.Name = p.Name;
        _project.SimValues = p.SimValues;
        _project.SimStrings = p.SimStrings;
        _baseline = json;
        _screen = Math.Min(screen, _project.Screens.Count - 1);
        _selected = null;
        _dirty = true;
        RefreshAll();
    }

    private bool IsEditingText() => _props.ActiveControl is TextBox or ComboBox;

    // ================================================================= refresco

    private void RefreshScreenList()
    {
        _suppress = true;
        _screens.BeginUpdate();
        _screens.Items.Clear();
        foreach (var s in _project.Screens) _screens.Items.Add(s);
        _screens.SelectedIndex = _screen;
        _screens.EndUpdate();
        _screenNames = _project.Screens.Select(s => s.Name).ToArray();
        _suppress = false;
    }

    private void RefreshAll()
    {
        RefreshScreenList();
        _canvas.Screen = CurrentScreen;
        RefreshElements();
        RefreshVars();
        _props.SelectedObject = (object?)_selected ?? CurrentScreen;
        UpdatePackInfo();
        UpdateTitle();
        _canvas.Invalidate();
    }

    /// <summary>Refresco después de una edición (sin reconstruir todo).</summary>
    private void RefreshLight()
    {
        if (!_project.Screens.Select(s => s.Name).SequenceEqual(_screenNames) || _screens.Items.Count != _project.Screens.Count)
            RefreshScreenList();
        RefreshElements();
        RefreshVars();
        _props.Refresh();
        UpdatePackInfo();
        UpdateTitle();
        _canvas.Invalidate();
    }

    private void RefreshElements()
    {
        _suppress = true;
        _elements.BeginUpdate();
        _elements.Items.Clear();
        foreach (var e in CurrentScreen.Elements) _elements.Items.Add(e);
        _elements.SelectedItem = _selected;
        _elements.EndUpdate();
        _suppress = false;
    }

    private void RefreshVars()
    {
        var nums = _project.NumericVariables();
        var strs = _project.StringVariables();
        var wanted = nums.Select(n => (Name: n, Kind: "número")).Concat(strs.Select(s => (Name: s, Kind: "texto"))).ToList();
        bool same = _vars.Rows.Count == wanted.Count &&
                    wanted.Select((w, i) => (string)_vars.Rows[i].Cells[0].Value! == w.Name && (string)_vars.Rows[i].Cells[1].Value! == w.Kind).All(b => b);
        if (same) return;
        _vars.CellValueChanged -= OnVarEdited;
        _vars.Rows.Clear();
        foreach (var n in nums) _vars.Rows.Add(n, "número", _sim.GetValue(n).ToString());
        foreach (var s in strs) _vars.Rows.Add(s, "texto", _sim.GetString(s));
        _vars.CellValueChanged += OnVarEdited;
    }

    private void UpdatePackInfo()
    {
        try
        {
            var pack = PackWriter.Build(_project);
            _packInfo.Text = $"Paquete: {pack.Data.Length} bytes · {_project.Screens.Count} pantallas" + (pack.Warnings.Count > 0 ? $" · {pack.Warnings.Count} avisos" : "");
            _packInfo.ToolTipText = string.Join(Environment.NewLine, pack.Warnings);
        }
        catch (Exception ex) { _packInfo.Text = ex.Message; }
    }

    private void UpdateTitle() =>
        Text = $"GLCD Designer - {(_path is null ? _project.Name : Path.GetFileName(_path))}{(_dirty ? " *" : "")}";

    private void UpdateSimStatus()
    {
        if (_simBtn.Checked) _devStatus.Text = $"Simulación: {_sim.Screen?.Name}";
    }

    // ================================================================= selección

    private void SelectScreen(int index)
    {
        _screen = Math.Clamp(index, 0, _project.Screens.Count - 1);
        _selected = null;
        _canvas.Screen = CurrentScreen;
        _canvas.Selected = null;
        if (_screens.SelectedIndex != _screen) { _suppress = true; _screens.SelectedIndex = _screen; _suppress = false; }
        RefreshElements();
        _props.SelectedObject = CurrentScreen;
        if (_simBtn.Checked) _sim.Show(_screen);
        _canvas.Invalidate();
    }

    private void SelectElement(GlcdElement? el, bool fromList = false)
    {
        _selected = el;
        _canvas.Selected = el;
        if (!fromList) { _suppress = true; _elements.SelectedItem = el; _suppress = false; }
        _props.SelectedObject = (object?)el ?? CurrentScreen;
        _canvas.Invalidate();
    }

    private void SetTool(Tool t)
    {
        _canvas.Tool = t;
        foreach (var (tool, b) in _toolButtons) b.Checked = tool == t;
        _canvas.Cursor = t == Tool.Select ? Cursors.Default : Cursors.Cross;
    }

    private void SetSimulate(bool on)
    {
        _canvas.Simulate = on;
        if (on) { _sim.ClearHistory(); _sim.Show(_screen); _canvas.Focus(); }
        else { _devStatus.Text = _dev is null ? "Desconectado" : $"Conectado a {_dev.PortName}"; }
        _canvas.Invalidate();
    }

    // ================================================================= edición

    private void OnPropertyChanged(object? s, PropertyValueChangedEventArgs e)
    {
        if (_props.SelectedObject is GlcdScreen scr && e.ChangedItem?.PropertyDescriptor?.Name == nameof(GlcdScreen.Name))
        {
            string old = e.OldValue as string ?? "";
            string name = scr.Name.Trim();
            if (name.Length == 0 || _project.Screens.Count(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) > 1)
            {
                scr.Name = old;
                Error("El nombre está vacío o ya existe otra pantalla con ese nombre.");
            }
            else
            {
                scr.Name = name;
                foreach (var x in _project.Screens)
                {
                    if (string.Equals(x.BackScreen, old, StringComparison.OrdinalIgnoreCase)) x.BackScreen = name;
                    foreach (var m in x.Elements.OfType<MenuElement>())
                        foreach (var it in m.Items)
                            if (string.Equals(it.Target, old, StringComparison.OrdinalIgnoreCase)) it.Target = name;
                }
            }
        }
        CommitChange();
    }

    private void DeleteElement()
    {
        if (_selected is null) return;
        CurrentScreen.Elements.Remove(_selected);
        SelectElement(null);
        CommitChange();
    }

    private void DuplicateElement()
    {
        if (_selected is null) return;
        var copy = ProjectIO.Clone<GlcdElement>(_selected);
        copy.Move(4, 4);
        CurrentScreen.Elements.Add(copy);
        SelectElement(copy);
        CommitChange();
    }

    /// <summary>+1/-1 un paso; int.MaxValue = al frente; int.MinValue = al fondo.</summary>
    private void Reorder(int delta)
    {
        if (_selected is null) return;
        var list = CurrentScreen.Elements;
        int i = list.IndexOf(_selected);
        int j = delta == int.MaxValue ? list.Count - 1 : delta == int.MinValue ? 0 : Math.Clamp(i + delta, 0, list.Count - 1);
        if (i == j) return;
        list.RemoveAt(i);
        list.Insert(j, _selected);
        CommitChange();
    }

    private void AddScreen(GlcdScreen? copyFrom)
    {
        var s = copyFrom is null ? new GlcdScreen() : ProjectIO.Clone(copyFrom);
        s.Name = _project.UniqueScreenName(copyFrom?.Name ?? "Pantalla");
        if (copyFrom is null && _project.Screens.Count > 0) s.BackScreen = _project.Screens[0].Name;
        _project.Screens.Insert(_screen + 1, s);
        _screen++;
        _selected = null;
        RefreshAll();
        CommitChange();
    }

    private void DeleteScreen()
    {
        if (_project.Screens.Count <= 1) { Error("El proyecto necesita al menos una pantalla."); return; }
        var s = CurrentScreen;
        if (MessageBox.Show(this, $"¿Eliminar la pantalla \"{s.Name}\"?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        _project.Screens.Remove(s);
        foreach (var x in _project.Screens)
        {
            if (string.Equals(x.BackScreen, s.Name, StringComparison.OrdinalIgnoreCase)) x.BackScreen = "";
            foreach (var m in x.Elements.OfType<MenuElement>())
                foreach (var it in m.Items)
                    if (string.Equals(it.Target, s.Name, StringComparison.OrdinalIgnoreCase)) it.Target = "";
        }
        _screen = Math.Min(_screen, _project.Screens.Count - 1);
        _selected = null;
        RefreshAll();
        CommitChange();
    }

    private void MoveScreen(int delta)
    {
        int j = _screen + delta;
        if (j < 0 || j >= _project.Screens.Count) return;
        var s = CurrentScreen;
        _project.Screens.RemoveAt(_screen);
        _project.Screens.Insert(j, s);
        _screen = j;
        RefreshAll();
        CommitChange();
    }

    private (int W, int H, byte[] Data)? PickImage()
    {
        using var dlg = new OpenFileDialog { Filter = "Imágenes|*.png;*.bmp;*.jpg;*.jpeg;*.gif|Todos (*.*)|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
        try
        {
            using var img = Image.FromFile(dlg.FileName);
            using var f = new ImageImportForm(img);
            if (f.ShowDialog(this) != DialogResult.OK) return null;
            return (f.ResultWidth, f.ResultHeight, f.ResultData);
        }
        catch (Exception ex) { Error($"No se pudo leer la imagen:\n{ex.Message}"); return null; }
    }

    private void InsertBitmap(Point at)
    {
        if (PickImage() is not { } img) return;
        var el = new BitmapElement { X = at.X, Y = at.Y, W = img.W, H = img.H, Data = img.Data, Name = "imagen" };
        CurrentScreen.Elements.Add(el);
        SetTool(Tool.Select);
        SelectElement(el);
        CommitChange();
    }

    private void ReplaceBitmap()
    {
        if (_selected is not BitmapElement b) { Error("Seleccioná primero un elemento Imagen."); return; }
        if (PickImage() is not { } img) return;
        b.W = img.W; b.H = img.H; b.Data = img.Data;
        CommitChange();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool editorFocus = _canvas.Focused || _elements.Focused || _screens.Focused;
        if (editorFocus && !_simBtn.Checked)
        {
            if (keyData == Keys.Delete) { DeleteElement(); return true; }
            if (keyData == (Keys.Control | Keys.D)) { DuplicateElement(); return true; }
            if (keyData == Keys.Escape) { SetTool(Tool.Select); SelectElement(null); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ================================================================= simulación

    private void OnVarEdited(object? s, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 2) return;
        var row = _vars.Rows[e.RowIndex];
        string name = (string)row.Cells[0].Value!;
        string text = row.Cells[2].Value?.ToString() ?? "";
        if ((string)row.Cells[1].Value! == "número")
        {
            if (!int.TryParse(text, out int v)) { row.Cells[2].Value = _sim.GetValue(name).ToString(); return; }
            _sim.SetValue(name, v);
            _ = SendValue(name, v);
        }
        else
        {
            _sim.SetString(name, text);
            _ = SendString(name, text);
        }
        _dirty = true;
        UpdateTitle();
        _canvas.Invalidate();
    }

    private void Animate()
    {
        _animT += 0.06;
        _animTick++;
        var vars = _project.NumericVariables();
        for (int i = 0; i < vars.Count; i++)
        {
            var (min, max) = RangeOf(vars[i]);
            double f = 0.5 + 0.42 * Math.Sin(_animT * (1 + i * 0.37)) + 0.06 * Math.Sin(_animT * 5.3 + i);
            int v = min + (int)Math.Round((max - min) * f);
            _sim.SetValue(vars[i], v);
            foreach (DataGridViewRow r in _vars.Rows)
                if ((string)r.Cells[0].Value! == vars[i] && !r.Cells[2].IsInEditMode)
                {
                    _vars.CellValueChanged -= OnVarEdited;
                    r.Cells[2].Value = v.ToString();
                    _vars.CellValueChanged += OnVarEdited;
                }
            if (_animTick % 3 == 0) _ = SendValue(vars[i], v);
        }
        _canvas.Invalidate();
    }

    private (int Min, int Max) RangeOf(string var)
    {
        foreach (var e in _project.Screens.SelectMany(s => s.Elements))
            switch (e)
            {
                case BarElement b when Eq(b.Variable, var): return (b.Min, b.Max);
                case GaugeElement g when Eq(g.Variable, var): return (g.Min, g.Max);
                case ChartElement c when Eq(c.Variable, var): return (c.Min, c.Max);
            }
        var val = _project.Screens.SelectMany(s => s.Elements).OfType<ValueElement>().FirstOrDefault(v => Eq(v.Variable, var));
        int top = 100;
        if (val is not null) for (int i = 0; i < val.Decimals; i++) top *= 10;
        return (0, top);
        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    // ================================================================= exportar

    private PackResult? BuildPack(bool showWarnings)
    {
        try
        {
            var pack = PackWriter.Build(_project);
            if (showWarnings && pack.Warnings.Count > 0)
                MessageBox.Show(this, string.Join(Environment.NewLine, pack.Warnings), "Avisos del paquete", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return pack;
        }
        catch (Exception ex) { Error(ex.Message); return null; }
    }

    private void ExportC()
    {
        if (BuildPack(true) is not { } pack) return;
        using var dlg = new FolderBrowserDialog { Description = "Carpeta User/ del proyecto de MounRiver", UseDescriptionForTitle = true, SelectedPath = _exportDir };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _exportDir = dlg.SelectedPath;
        var (h, c) = CCodeGenerator.Generate(_project, pack);
        File.WriteAllText(Path.Combine(_exportDir, "gui_pack.h"), h);
        File.WriteAllText(Path.Combine(_exportDir, "gui_pack.c"), c);
        Log($"Exportado gui_pack.c / gui_pack.h ({pack.Data.Length} bytes) en {_exportDir}");
        MessageBox.Show(this, $"Se generaron gui_pack.c y gui_pack.h ({pack.Data.Length} bytes).\nCompilá y grabá el firmware para usarlos.", "Código C", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportGpk()
    {
        if (BuildPack(true) is not { } pack) return;
        using var dlg = new SaveFileDialog { Filter = "Paquete GLCD (*.gpk)|*.gpk", FileName = Path.GetFileNameWithoutExtension(_path ?? _project.Name) + ".gpk" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllBytes(dlg.FileName, pack.Data);
        Log($"Paquete guardado: {dlg.FileName} ({pack.Data.Length} bytes)");
    }

    private void ExportPng()
    {
        using var dlg = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = CurrentScreen.Name + ".png" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var canvas = new MonoCanvas();
        ScreenRenderer.Render(canvas, CurrentScreen, _sim);
        const int z = 4;
        using var bmp = new Bitmap(128 * z, 64 * z);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(CanvasControl.LcdBack);
            using var b = new SolidBrush(CanvasControl.LcdPixel);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 128; x++)
                    if (canvas.Get(x, y)) g.FillRectangle(b, x * z, y * z, z, z);
        }
        bmp.Save(dlg.FileName, ImageFormat.Png);
    }

    // ================================================================= dispositivo

    private void RefreshPorts()
    {
        string? cur = _ports.SelectedItem as string;
        _ports.Items.Clear();
        foreach (var p in SerialTransport.Ports()) _ports.Items.Add(p);
        if (cur is not null && _ports.Items.Contains(cur)) _ports.SelectedItem = cur;
        else if (_ports.Items.Count > 0) _ports.SelectedIndex = _ports.Items.Count - 1;
    }

    private void UpdateDeviceUi()
    {
        bool on = _dev is not null;
        _connectBtn.Text = on ? "Desconectar" : "Conectar";
        _ports.Enabled = !on;
        foreach (var i in _deviceItems) i.Enabled = on && !_sending;
        if (!_simBtn.Checked && !_sending) _devStatus.Text = on ? $"Conectado a {_dev!.PortName}" : "Desconectado";
    }

    private async Task ToggleConnect()
    {
        if (_dev is not null)
        {
            _dev.Dispose();
            _dev = null;
            Log("Desconectado.");
            UpdateDeviceUi();
            return;
        }
        if (_ports.SelectedItem is not string port) { Error("Elegí un puerto COM."); return; }
        try
        {
            var dev = new DeviceClient(new SerialTransport(port));
            dev.TextLine += line => BeginInvoke(new Action(() => Log(line)));
            dev.Open();
            _dev = dev;
            UpdateDeviceUi();
            Log($"Puerto {port} abierto a 115200 baudios.");
            await Ping();
        }
        catch (Exception ex)
        {
            _dev?.Dispose(); _dev = null;
            UpdateDeviceUi();
            Error($"No se pudo abrir {port}:\n{ex.Message}");
        }
    }

    private async Task Ping()
    {
        if (_dev is null) return;
        try
        {
            var info = await _dev.PingAsync();
            Log($"CH32V307 responde: protocolo v{info.Version}, flash W25Q32 {(info.FlashOk ? "detectada" : "NO detectada")}, paquete máx. {info.MaxPack} bytes.");
            _devStatus.Text = $"Conectado a {_dev.PortName} · flash {(info.FlashOk ? "OK" : "no detectada")}";
        }
        catch (Exception ex) { Log($"Ping: {ex.Message} (¿firmware GUI cargado? ¿TX/RX cruzados?)"); }
    }

    private async Task DeviceCall(Func<DeviceClient, Task> action, string? done = null)
    {
        if (_dev is null) { Error("Conectá primero el dispositivo."); return; }
        try { await action(_dev); if (done is not null) Log(done); }
        catch (Exception ex) { Log($"Error: {ex.Message}"); }
    }

    private async Task<bool> SendLive(bool quiet = false)
    {
        if (_dev is null) { if (!quiet) Error("Conectá primero el dispositivo."); return false; }
        if (_sending || BuildPack(!quiet) is not { } pack) return false;
        _sending = true;
        UpdateDeviceUi();
        _progress.Visible = true;
        _progress.Value = 0;
        _devStatus.Text = $"Enviando {pack.Data.Length} bytes...";
        try
        {
            await _dev.SendPackAsync(pack.Data, new Progress<int>(p => _progress.Value = Math.Clamp(p, 0, 100)));
            await _dev.ShowAsync(_screen);
            await SendAllValues(pack);
            Log($"Proyecto enviado ({pack.Data.Length} bytes). Mostrando \"{CurrentScreen.Name}\".");
            return true;
        }
        catch (Exception ex) { Log($"Error al enviar: {ex.Message}"); return false; }
        finally
        {
            _sending = false;
            _progress.Visible = false;
            UpdateDeviceUi();
        }
    }

    private async Task SaveToFlash()
    {
        if (!await SendLive()) return;
        _devStatus.Text = "Grabando en la flash W25Q32...";
        await DeviceCall(d => d.SaveFlashAsync(), "Proyecto grabado en la flash: se cargará solo al encender.");
        UpdateDeviceUi();
    }

    private async Task SendAllValues(PackResult? pack = null)
    {
        if (_dev is null) return;
        pack ??= BuildPack(false);
        if (pack is null) return;
        try
        {
            for (int i = 0; i < pack.Context.Variables.Count; i++) await _dev.SetValueAsync(i, _sim.GetValue(pack.Context.Variables[i]));
            for (int i = 0; i < pack.Context.Strings.Count; i++) await _dev.SetStringAsync(i, _sim.GetString(pack.Context.Strings[i]));
        }
        catch (Exception ex) { Log($"Valores: {ex.Message}"); }
    }

    private async Task SendValue(string name, int v)
    {
        if (_dev is null || _sending || !_liveValsBtn.Checked) return;
        int id = _project.NumericVariables().FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (id < 0) return;
        try { await _dev.SetValueAsync(id, v); } catch (Exception ex) { Log($"SETVAL: {ex.Message}"); }
    }

    private async Task SendString(string name, string s)
    {
        if (_dev is null || _sending || !_liveValsBtn.Checked) return;
        int id = _project.StringVariables().FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (id < 0) return;
        try { await _dev.SetStringAsync(id, s); } catch (Exception ex) { Log($"SETSTR: {ex.Message}"); }
    }

    // ================================================================= utilidades

    private void Log(string line)
    {
        _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
    }

    private void Error(string msg) => MessageBox.Show(this, msg, "GLCD Designer", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void ShowHelp() => MessageBox.Show(this, """
        Lienzo
          Clic                Seleccionar (herramienta Seleccionar)
          Arrastrar           Mover el elemento / dibujar con otras herramientas
          Flechas             Mover 1 px (Ctrl: 8 px)
          Shift + flechas     Cambiar tamaño, escala o dígitos
          Supr / Ctrl+D       Eliminar / duplicar
          Esc                 Volver a Seleccionar

        Simulación (botón Simular)
          ↑ ↓                 Mover la selección del menú
          Enter / →           Entrar en la opción
          Esc / ← / Retroceso Volver a la pantalla anterior

        Dispositivo
          F5  Enviar el proyecto a la RAM y mostrar la pantalla actual
          F6  Mostrar la pantalla actual
          F7  Enviar y grabar en la flash W25Q32
        """, "Atajos", MessageBoxButtons.OK, MessageBoxIcon.Information);
}
