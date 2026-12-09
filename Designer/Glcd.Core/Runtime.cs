namespace Glcd.Core;

/// <summary>Teclas de navegación (mismos códigos que el firmware).</summary>
public enum GuiKey : byte { None = 0, Up = 1, Down = 2, Ok = 3, Back = 4 }

/// <summary>Datos que necesitan los elementos dinámicos al dibujarse.</summary>
public sealed class RenderContext(SimState state)
{
    public SimState State { get; } = state;
    public int Value(string var) => State.GetValue(var);
    public string Text(string var) => State.GetString(var);
    public IReadOnlyList<int> History(string var) => State.GetHistory(var);
    public (int Sel, int Top) MenuState(MenuElement m) => State.GetMenu(m);
}

/// <summary>
/// Estado de simulación: valores, textos, historial de gráficos, menús y pantalla actual.
/// La navegación replica exactamente la lógica de gui.c.
/// </summary>
public sealed class SimState
{
    public const int HistoryLength = 126;

    private readonly Dictionary<string, List<int>> _history = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<MenuElement, (int Sel, int Top)> _menus = [];

    public GlcdProject Project { get; set; }
    public int ScreenIndex { get; private set; }
    public event Action<int>? ScreenChanged;
    public event Action<int, int>? MenuSelected;   // pantalla, ítem (destino vacío)

    public SimState(GlcdProject project) => Project = project;

    public GlcdScreen? Screen => ScreenIndex >= 0 && ScreenIndex < Project.Screens.Count ? Project.Screens[ScreenIndex] : null;

    public int GetValue(string var) =>
        Project.SimValues.FirstOrDefault(kv => string.Equals(kv.Key, var, StringComparison.OrdinalIgnoreCase)).Value;

    public string GetString(string var) =>
        Project.SimStrings.FirstOrDefault(kv => string.Equals(kv.Key, var, StringComparison.OrdinalIgnoreCase)).Value ?? "";

    public void SetValue(string var, int v)
    {
        var key = Project.SimValues.Keys.FirstOrDefault(k => string.Equals(k, var, StringComparison.OrdinalIgnoreCase)) ?? var;
        Project.SimValues[key] = v;
        if (!_history.TryGetValue(var, out var h)) _history[var] = h = [];
        h.Add(v);
        if (h.Count > HistoryLength) h.RemoveAt(0);
    }

    public void SetString(string var, string s)
    {
        var key = Project.SimStrings.Keys.FirstOrDefault(k => string.Equals(k, var, StringComparison.OrdinalIgnoreCase)) ?? var;
        Project.SimStrings[key] = s;
    }

    /// <summary>Historial; si nunca se cargaron muestras genera una onda de ejemplo.</summary>
    public IReadOnlyList<int> GetHistory(string var)
    {
        if (_history.TryGetValue(var, out var h) && h.Count > 0) return h;
        var chart = Project.Screens.SelectMany(s => s.Elements).OfType<ChartElement>()
            .FirstOrDefault(c => string.Equals(c.Variable, var, StringComparison.OrdinalIgnoreCase));
        int min = chart?.Min ?? 0, max = chart?.Max ?? 100;
        var demo = new List<int>(HistoryLength);
        for (int i = 0; i < HistoryLength; i++)
            demo.Add(min + (int)((max - min) * (0.5 + 0.4 * Math.Sin(i / 9.0) + 0.08 * Math.Sin(i / 2.3))));
        return demo;
    }

    public void ClearHistory() => _history.Clear();

    public (int Sel, int Top) GetMenu(MenuElement m) => _menus.TryGetValue(m, out var s) ? s : (0, 0);

    public void Show(int index)
    {
        if (index < 0 || index >= Project.Screens.Count) return;
        ScreenIndex = index;
        _menus.Clear();
        ScreenChanged?.Invoke(index);
    }

    /// <summary>Procesa una tecla. Devuelve true si cambió algo.</summary>
    public bool Key(GuiKey key)
    {
        var scr = Screen;
        if (scr is null) return false;
        var menu = scr.Elements.OfType<MenuElement>().FirstOrDefault();
        switch (key)
        {
            case GuiKey.Up or GuiKey.Down when menu is { Items.Count: > 0 }:
            {
                var (sel, top) = GetMenu(menu);
                sel = Math.Clamp(sel + (key == GuiKey.Down ? 1 : -1), 0, menu.Items.Count - 1);
                if (sel < top) top = sel;
                if (sel >= top + menu.VisibleRows) top = sel - menu.VisibleRows + 1;
                _menus[menu] = (sel, top);
                return true;
            }
            case GuiKey.Ok when menu is { Items.Count: > 0 }:
            {
                var (sel, _) = GetMenu(menu);
                int target = Project.ScreenIndex(menu.Items[sel].Target);
                if (target >= 0) { Show(target); return true; }
                MenuSelected?.Invoke(ScreenIndex, sel);
                return false;
            }
            case GuiKey.Back:
            {
                int target = Project.ScreenIndex(scr.BackScreen);
                if (target >= 0) { Show(target); return true; }
                return false;
            }
        }
        return false;
    }
}

public static class ScreenRenderer
{
    public static void Render(MonoCanvas c, GlcdScreen screen, SimState state)
    {
        var ctx = new RenderContext(state);
        c.Clear();
        foreach (var e in screen.Elements) e.Render(c, ctx);
        if (screen.Inverted) c.Invert();
    }
}
