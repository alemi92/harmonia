using Harmonia.Canvas;

/// <summary>Types odd things into every box a person can type in, and draws the screens after each. An error while drawing closes the whole window,
/// so nothing that a person types may cause one.</summary>
static class OddWords
{
    static readonly string[] words = ["", " ", "-", ".", "-5", "0", "5", "500", "1e9", "-1e9", "1e300", "NaN", "abc", "0.0000001", "∞"];

    public static List<string> Try(Catalog cat, Diagram example)
    {
        var wrong = new SortedSet<string>(); var json = example.Write();
        void Look(string what, Engine e)
        {
            try { var p = new StrictPainter(); new Scene(e).Draw(p, Palette.Light); new PlantView(e).Draw(p, Palette.Light, 1234); p.Done(); foreach (var n in e.Doc.Nodes.Where(n => n.Kind == "screen")) new Scene(e).DrawScreen(p, Palette.Light, n, 900, 500); }
            catch (Exception x) { wrong.Add($"{what}: {x.GetType().Name}, {x.Message.Split('\n')[0]}"); }
        }
        Engine Fresh(string text) { var e = new Engine(Diagram.Read(text, cat), cat); for (var k = 0; k < 4; k++) e.Step(e.Doc.Step); return e; }

        // Each kind of part alone, and each part of the example with its wires, with one odd setting at a time.
        foreach (var kind in cat.Kinds.Values) foreach (var s in kind.Settings) foreach (var word in words)
        {
            var d = Diagram.Read(json, cat); d.Nodes.Clear(); d.Wires.Clear(); d.View.Items.Clear(); d.View.Pipes.Clear(); var n = d.Add(kind, 0, 0); if (kind.Id == "plot") d.View.Add("trend", "Plot", 0, 0, n.Id); var what = $"{kind.Name}, \"{s.Label}\" set to \"{word}\"";
            try { var e = new Engine(d, cat); e.Step(d.Step); n.Set[s.Key] = word; e.Compile(); for (var k = 0; k < 3; k++) e.Step(d.Step); Safety.Inspect(d, cat); Look(what, e); } catch (Exception x) { wrong.Add($"{what}: {x.GetType().Name}, {x.Message.Split('\n')[0]}"); }
        }
        foreach (var id in example.Nodes.Select(n => n.Id)) foreach (var key in example.Find(id)!.Set.Keys) foreach (var word in words)
        {
            var e = Fresh(json); var n = e.Doc.Find(id)!; var what = $"{n.Title}, \"{key}\" set to \"{word}\"";
            try { n.Set[key] = word; e.Compile(); for (var k = 0; k < 3; k++) e.Step(e.Doc.Step); Safety.Inspect(e.Doc, cat); Look(what, e); } catch (Exception x) { wrong.Add($"{what}: {x.GetType().Name}, {x.Message.Split('\n')[0]}"); }
        }
        // The boxes on the plant view: the scale of a gauge and the channel of a running signal.
        double?[] numbers = [null, -5, 0, 5, 1e9, -1e9, 1e300];
        foreach (var id in example.View.Items.Select(i => i.Id)) foreach (var number in numbers) foreach (var (field, set) in new (string, Action<PlantItem>)[] { ("bottom", i => i.Min = number), ("top", i => i.Max = number), ("running channel", i => i.Run = number), ("reading at full speed", i => i.Full = number) })
        {
            var e = Fresh(json); var i = e.Doc.View.Find(id)!; set(i); var what = $"{i.Label}, {field} set to {number}"; try { e.Step(e.Doc.Step); Look(what, e); } catch (Exception x) { wrong.Add($"{what}: {x.GetType().Name}, {x.Message.Split('\n')[0]}"); }
        }
        return [.. wrong];
    }

    /// <summary>Refuses what a real screen can't draw.</summary>
    sealed class StrictPainter : ILightPainter
    {
        int deep; // every Push, Clip and Fade needs its Pop
        static void Fine(Paint p) { if (p.Shade is not { } s) return; Fine(s.X1, s.Y1, s.X2, s.Y2, s.R); foreach (var (at, _) in s.Stops) if (at is not (>= 0 and <= 1)) throw new ArithmeticException("light and shade have a stop outside 0 to 1"); }
        static void Fine(Outline o) { Fine(o.D.ToArray()); if (o.D.Count == 0) throw new ArithmeticException("it draws a shape with no points"); }
        public void Fill(Outline o, Paint paint) { Fine(o); Fine(paint); }
        public void Stroke(Outline o, Paint paint, double w, double[]? dash = null, double off = 0, bool round = true) { Fine(o); Fine(paint); Fine(w, off); if (dash != null) { Fine(dash); if (dash.Sum() <= 0 || dash.Min() < 0) throw new ArithmeticException("it draws dashes of no length"); } }
        public void Push(double x, double y, double turn = 0, double sx = 1, double? sy = null) { Fine(x, y, turn, sx, sy ?? sx); deep++; }
        public void Clip(Outline o) { Fine(o); deep++; } public void Fade(double a) { Fine(a); deep++; } public void Pop() { if (--deep < 0) throw new ArithmeticException("it takes back more than it did"); }
        public void Done() { if (deep != 0) throw new ArithmeticException("it leaves something turned, cut out or faded"); }
        public void Dot(double x, double y, double r, Paint fill, Hue? stroke = null, double sw = 1.4) { Fine(x, y, r, sw); Fine(fill); }
        public void Rect(double x, double y, double w, double h, double r, Paint fill, Hue? stroke = null, double sw = 1) { Fine(x, y, w, h, r, sw); Fine(fill); }
        public void Poly(IReadOnlyList<(double X, double Y)> points, Hue fill, Hue? stroke = null, double sw = 1) => Fine(points);
        public void Line(IReadOnlyList<(double X, double Y)> points, Hue stroke, double w, LineStyle style = LineStyle.Plain) => Fine(points);
        public void Text(double x, double y, string s, double size, bool bold, Hue fill, int align = -1) => Text(x, y, s, size, bold, "", align);
        static void Fine(params double[] all) { foreach (var v in all) if (!double.IsFinite(v)) throw new ArithmeticException("it draws at a place that isn't a number"); }
        static void Fine(IReadOnlyList<(double X, double Y)> points) { if (points.Count == 0) throw new ArithmeticException("it draws a line with no points"); foreach (var (x, y) in points) Fine(x, y); }
        public void Rect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double sw = 1) => Fine(x, y, w, h, r, sw);
        public void Head(double x, double y, double w, double h, double r, string fill) => Fine(x, y, w, h, r);
        public void Text(double x, double y, string s, double size, bool bold, string fill, int align = -1) { Fine(x, y, size); if (s.Length > 200) throw new ArithmeticException($"it writes a text of {s.Length} letters"); }
        public void Dot(double x, double y, double r, string fill, string? stroke, double sw = 1.4) => Fine(x, y, r, sw);
        public void Line(IReadOnlyList<(double X, double Y)> points, string stroke, double w, LineStyle style = LineStyle.Plain) => Fine(points);
        public void Poly(IReadOnlyList<(double X, double Y)> points, string fill, string? stroke = null, double sw = 1) => Fine(points);
        public void Curve(Curve c, string stroke, double w, WireStyle style) => Fine(c.X1, c.Y1, c.Ax, c.Ay, c.Bx, c.By, c.X2, c.Y2);
    }
}
