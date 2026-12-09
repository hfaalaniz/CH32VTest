using Glcd.Core;

// glcd - herramienta de línea de comandos de GlcdDesigner
//   glcd export <proyecto.glcd> <carpeta>   genera gui_pack.c, gui_pack.h y proyecto.gpk
//   glcd render <proyecto.glcd> <carpeta>   dibuja cada pantalla en un .pbm (128x64)
//   glcd sample <proyecto.glcd>             crea el proyecto de demostración

if (args.Length < 2)
{
    Console.WriteLine("""
        glcd export <proyecto.glcd> <carpeta>   Genera gui_pack.c / gui_pack.h / .gpk
        glcd render <proyecto.glcd> <carpeta>   Dibuja cada pantalla en un .pbm
        glcd sample <proyecto.glcd>             Crea el proyecto de demostración
        """);
    return 1;
}

try
{
    switch (args[0])
    {
        case "export":
        {
            var p = ProjectIO.Load(args[1]);
            var pack = PackWriter.Build(p);
            Directory.CreateDirectory(args[2]);
            var (h, c) = CCodeGenerator.Generate(p, pack);
            File.WriteAllText(Path.Combine(args[2], "gui_pack.h"), h);
            File.WriteAllText(Path.Combine(args[2], "gui_pack.c"), c);
            File.WriteAllBytes(Path.Combine(args[2], Path.GetFileNameWithoutExtension(args[1]) + ".gpk"), pack.Data);
            Console.WriteLine($"Paquete: {pack.Data.Length} bytes, {p.Screens.Count} pantallas, " +
                              $"{pack.Context.Variables.Count} variables, {pack.Context.Strings.Count} textos.");
            foreach (var w in pack.Warnings) Console.WriteLine($"Aviso: {w}");
            return 0;
        }
        case "render":
        {
            var p = ProjectIO.Load(args[1]);
            Directory.CreateDirectory(args[2]);
            var sim = new SimState(p);
            var canvas = new MonoCanvas();
            for (int i = 0; i < p.Screens.Count; i++)
            {
                sim.Show(i);
                ScreenRenderer.Render(canvas, p.Screens[i], sim);
                string file = Path.Combine(args[2], $"{i:00}_{CCodeGenerator.Identifier("", p.Screens[i].Name).ToLowerInvariant()}.pbm");
                using var fs = File.Create(file);
                fs.Write("P4\n128 64\n"u8);
                fs.Write(canvas.Buffer);
                Console.WriteLine(file);
            }
            return 0;
        }
        case "stress":   // prueba interna: proyecto aleatorio con todos los elementos
            ProjectIO.Save(Stress.Create(int.Parse(args[1])), args[2]);
            return 0;
        case "keys":     // prueba interna: aplica teclas (U D O B) y dibuja
        {
            var p = ProjectIO.Load(args[1]);
            var sim = new SimState(p);
            var canvas = new MonoCanvas();
            sim.Show(0);
            foreach (char k in args[2]) sim.Key(k switch { 'U' => GuiKey.Up, 'D' => GuiKey.Down, 'O' => GuiKey.Ok, _ => GuiKey.Back });
            ScreenRenderer.Render(canvas, sim.Screen!, sim);
            using var fs = File.Create(args[3]);
            fs.Write("P4\n128 64\n"u8);
            fs.Write(canvas.Buffer);
            Console.WriteLine(sim.ScreenIndex);
            return 0;
        }
        case "simdump":  // prueba interna: valores de simulación por id, para el arnés en C
        {
            var p = ProjectIO.Load(args[1]);
            var sim = new SimState(p);
            var ctx = new PackContext(p);
            using var w = new StreamWriter(args[2]);
            for (int i = 0; i < ctx.Variables.Count; i++)
            {
                w.WriteLine($"V {i} {sim.GetValue(ctx.Variables[i])}");
                w.WriteLine($"H {i} " + string.Join(' ', sim.GetHistory(ctx.Variables[i])));
            }
            for (int i = 0; i < ctx.Strings.Count; i++) w.WriteLine($"S {i} {sim.GetString(ctx.Strings[i])}");
            return 0;
        }
        case "sample":
            ProjectIO.Save(Sample.Create(), args[1]);
            Console.WriteLine($"Creado {args[1]}");
            return 0;
        default:
            Console.Error.WriteLine($"Comando desconocido: {args[0]}");
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 2;
}

static class Sample
{
    static RectElement Bar() => new() { X = 0, Y = 0, W = 128, H = 11, Filled = true, Name = "barra_titulo" };
    static TextElement Title(string t) => new() { X = 3, Y = 2, Text = t, Mode = PxMode.Off, Name = "titulo" };

    public static GlcdProject Create()
    {
        var p = new GlcdProject { Name = "Demo CH32V307" };

        p.Screens.Add(new GlcdScreen
        {
            Name = "Inicio",
            Elements =
            [
                Bar(), Title("CH32V307  GLCD"),
                new MenuElement
                {
                    X = 0, Y = 14, W = 128, VisibleRows = 5, Name = "menu_principal",
                    Items =
                    [
                        new() { Text = "Sensores", Target = "Sensores" },
                        new() { Text = "Grafico", Target = "Grafico" },
                        new() { Text = "Medidor RPM", Target = "Medidor" },
                        new() { Text = "Sistema", Target = "Sistema" },
                        new() { Text = "Acerca de", Target = "Acerca" },
                        new() { Text = "Alternar LED", Target = "" },
                    ]
                }
            ]
        });

        p.Screens.Add(new GlcdScreen
        {
            Name = "Sensores", BackScreen = "Inicio",
            Elements =
            [
                Bar(), Title("SENSORES"),
                new TextElement { X = 2, Y = 15, Text = "Temp" },
                new ValueElement { X = 62, Y = 15, Variable = "temp", Digits = 5, Decimals = 1, Suffix = " C" },
                new BarElement { X = 2, Y = 25, W = 124, H = 9, Variable = "temp", Min = 0, Max = 1000 },
                new TextElement { X = 2, Y = 39, Text = "Humedad" },
                new ValueElement { X = 74, Y = 39, Variable = "hum", Digits = 3, Suffix = " %" },
                new BarElement { X = 2, Y = 49, W = 124, H = 9, Variable = "hum", Min = 0, Max = 100 },
            ]
        });

        p.Screens.Add(new GlcdScreen
        {
            Name = "Grafico", BackScreen = "Inicio",
            Elements =
            [
                Bar(), Title("TEMPERATURA"),
                new ValueElement { X = 86, Y = 2, Variable = "temp", Digits = 5, Decimals = 1, Mode = PxMode.Off },
                new ChartElement { X = 0, Y = 12, W = 128, H = 52, Variable = "temp", Min = 0, Max = 1000 },
            ]
        });

        p.Screens.Add(new GlcdScreen
        {
            Name = "Medidor", BackScreen = "Inicio",
            Elements =
            [
                Bar(), Title("MOTOR"),
                new GaugeElement { X = 64, Y = 52, R = 38, Variable = "rpm", Min = 0, Max = 3000 },
                new ValueElement { X = 46, Y = 56, Variable = "rpm", Digits = 4, Suffix = " rpm" },
                new TextElement { X = 2, Y = 56, Text = "0" },
                new TextElement { X = 104, Y = 56, Text = "3000" },
            ]
        });

        p.Screens.Add(new GlcdScreen
        {
            Name = "Sistema", BackScreen = "Inicio",
            Elements =
            [
                Bar(), Title("SISTEMA"),
                new TextElement { X = 2, Y = 16, Text = "Estado:" },
                new StringElement { X = 50, Y = 16, Variable = "estado", MaxLength = 12 },
                new TextElement { X = 2, Y = 28, Text = "Uptime:" },
                new ValueElement { X = 50, Y = 28, Variable = "uptime", Digits = 6, Suffix = " s" },
                new TextElement { X = 2, Y = 40, Text = "Flash:" },
                new StringElement { X = 50, Y = 40, Variable = "flash", MaxLength = 12 },
                new TextElement { X = 2, Y = 52, Text = "LED:" },
                new StringElement { X = 50, Y = 52, Variable = "led", MaxLength = 6 },
                new CircleElement { X = 118, Y = 54, R = 6, Name = "indicador" },
            ]
        });

        p.Screens.Add(new GlcdScreen
        {
            Name = "Acerca", BackScreen = "Inicio",
            Elements =
            [
                new RectElement { X = 0, Y = 0, W = 128, H = 64 },
                new BitmapElement { X = 6, Y = 6, W = 16, H = 16, Data = Logo(), Name = "logo" },
                new TextElement { X = 28, Y = 7, Text = "GLCD", Scale = 2 },
                new TextElement { X = 28, Y = 24, Text = "Designer v1" },
                new LineElement { X = 6, Y = 34, X2 = 121, Y2 = 34 },
                new TextElement { X = 6, Y = 39, Text = "ElectroNet" },
                new TextElement { X = 6, Y = 50, Text = "developers-soft.com" },
            ]
        });

        p.SimValues = new() { ["temp"] = 235, ["hum"] = 48, ["rpm"] = 1800, ["uptime"] = 125 };
        p.SimStrings = new() { ["estado"] = "OK", ["flash"] = "W25Q32", ["led"] = "ON" };
        return p;
    }

    /// <summary>Ícono 16x16: chip con patas.</summary>
    static byte[] Logo()
    {
        string[] rows =
        [
            "..#..#..#..#....",
            "..#..#..#..#....",
            "############....",
            "#..........#....",
            "#.########.#####",
            "#.#......#.#....",
            "#.#.####.#.#####",
            "#.#.#..#.#.#....",
            "#.#.#..#.#.#####",
            "#.#.####.#.#....",
            "#.#......#.#####",
            "#.########.#....",
            "#..........#....",
            "############....",
            "..#..#..#..#....",
            "..#..#..#..#....",
        ];
        var d = new byte[32];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                if (rows[y][x] == '#') d[y * 2 + x / 8] |= (byte)(0x80 >> (x & 7));
        return d;
    }
}

static class Stress
{
    public static GlcdProject Create(int seed)
    {
        var r = new Random(seed);
        var p = new GlcdProject { Name = $"stress{seed}" };
        int screens = 4;
        for (int si = 0; si < screens; si++)
        {
            var s = new GlcdScreen { Name = $"S{si}", Inverted = r.Next(4) == 0, BackScreen = si > 0 ? "S0" : "" };
            int n = r.Next(4, 10);
            for (int i = 0; i < n; i++)
            {
                GlcdElement e = r.Next(11) switch
                {
                    0 => new TextElement { Text = new string(Enumerable.Range(0, r.Next(1, 12)).Select(_ => (char)r.Next(32, 127)).ToArray()), Scale = r.Next(1, 4) },
                    1 => new LineElement { X2 = r.Next(128), Y2 = r.Next(64) },
                    2 => new RectElement { W = r.Next(1, 80), H = r.Next(1, 40), Filled = r.Next(2) == 0 },
                    3 => new CircleElement { R = r.Next(1, 30), Filled = r.Next(2) == 0 },
                    4 => Bmp(r),
                    5 => new ValueElement { Variable = $"v{r.Next(4)}", Digits = r.Next(1, 9), Decimals = r.Next(0, 4), Suffix = r.Next(2) == 0 ? "" : "%x", Scale = r.Next(1, 3) },
                    6 => new BarElement { Variable = $"v{r.Next(4)}", W = r.Next(5, 128), H = r.Next(5, 40), Min = r.Next(-50, 10), Max = r.Next(-20, 300), Vertical = r.Next(2) == 0 },
                    7 => new GaugeElement { Variable = $"v{r.Next(4)}", R = r.Next(6, 40), Min = -100, Max = r.Next(-100, 500) },
                    8 => new ChartElement { Variable = $"v{r.Next(4)}", W = r.Next(8, 128), H = r.Next(6, 64), Min = r.Next(-200, 0), Max = r.Next(1, 300) },
                    9 => new MenuElement { W = r.Next(12, 128), VisibleRows = r.Next(1, 7),
                          Items = Enumerable.Range(0, r.Next(1, 12)).Select(k => new MenuItem { Text = $"Item{k} largo texto", Target = r.Next(3) == 0 ? $"S{r.Next(screens)}" : "" }).ToList() },
                    _ => new StringElement { Variable = $"s{r.Next(3)}", MaxLength = r.Next(1, 21), Scale = r.Next(1, 3) },
                };
                e.X = r.Next(128); e.Y = r.Next(64);
                e.Mode = (PxMode)r.Next(3);
                s.Elements.Add(e);
            }
            p.Screens.Add(s);
        }
        for (int i = 0; i < 4; i++) p.SimValues[$"v{i}"] = r.Next(-30000, 30000) / (r.Next(3) + 1);
        for (int i = 0; i < 3; i++) p.SimStrings[$"s{i}"] = $"Cadena {i} abc";
        return p;
    }

    static BitmapElement Bmp(Random r)
    {
        int w = r.Next(1, 40), h = r.Next(1, 30);
        var d = new byte[(w + 7) / 8 * h];
        r.NextBytes(d);
        return new BitmapElement { W = w, H = h, Data = d, Opaque = r.Next(2) == 0 };
    }
}
